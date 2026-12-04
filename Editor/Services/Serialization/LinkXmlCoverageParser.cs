using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Moirai.Atropos.Editor
{
    /// <summary>
    /// link.xml 覆盖解析：只认有效的 .xml 文件与其中的 assembly fullname 声明。
    /// </summary>
    /// <remarks>
    /// Unity 只加载名为 <c>link.xml</c> 的文件；<c>link.xml.bak</c>、<c>*.backup.txt</c> 等不生效。 <br />
    /// 解析用 XDocument，天然忽略注释节点，避免正则把注释掉的 assembly 也算作覆盖。
    /// </remarks>
    public static class LinkXmlCoverageParser
    {
        /// <summary>一个程序集及其 link.xml 声明文件。</summary>
        public sealed class AssemblyCoverage
        {
            /// <summary>程序集短名。</summary>
            public string AssemblyName { get; }

            /// <summary>声明该程序集的 link.xml 路径集合。</summary>
            public IReadOnlyList<string> DeclarationFiles { get; }

            /// <summary>构造声明。</summary>
            public AssemblyCoverage(string assemblyName, IReadOnlyList<string> declarationFiles)
            {
                AssemblyName = assemblyName;
                DeclarationFiles = declarationFiles;
            }
        }

        /// <summary>解析 link.xml 文本中的 assembly fullname。</summary>
        public static IReadOnlyList<string> ParseAssemblies(string xml)
        {
            if (string.IsNullOrWhiteSpace(xml))
            {
                return new string[0];
            }

            XDocument document = XDocument.Parse(xml);
            var names = new List<string>();
            foreach (XElement element in document.Descendants("assembly"))
            {
                XAttribute fullName = element.Attribute("fullname");
                if (fullName == null || string.IsNullOrWhiteSpace(fullName.Value))
                {
                    continue;
                }

                names.Add(fullName.Value);
            }

            return names;
        }

        /// <summary>
        /// 发现工程内所有生效的 link.xml（Packages 与 Assets 下，排除 Source~ 等非导入目录）。
        /// </summary>
        public static IReadOnlyList<string> FindProjectLinkXmlPaths()
        {
            var found = new List<string>();
            string projectRoot = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
            foreach (string root in new[] { "Packages", "Assets" })
            {
                string absoluteRoot = Path.Combine(projectRoot, root);
                if (!Directory.Exists(absoluteRoot))
                {
                    continue;
                }

                foreach (string path in Directory.GetFiles(absoluteRoot, "link.xml", SearchOption.AllDirectories))
                {
                    string normalized = path.Replace('\\', '/');
                    if (normalized.Contains("/Source~/") || normalized.Contains("/Templates~/"))
                    {
                        continue;
                    }

                    found.Add(path);
                }
            }

            return found;
        }

        /// <summary>
        /// 从一批 link.xml 文件路径收集程序集声明（按程序集短名分组）。
        /// </summary>
        /// <param name="linkXmlPaths">候选文件路径；非生效文件与解析失败的文件跳过。</param>
        /// <returns>程序集 → 声明它的有效文件路径。</returns>
        public static IReadOnlyList<AssemblyCoverage> CollectDeclarations(IEnumerable<string> linkXmlPaths)
        {
            if (linkXmlPaths == null)
            {
                throw new System.ArgumentNullException(nameof(linkXmlPaths));
            }

            var groups = new Dictionary<string, List<string>>(System.StringComparer.Ordinal);
            foreach (string path in linkXmlPaths)
            {
                if (!IsEffectiveLinkXml(path) || !File.Exists(path))
                {
                    continue;
                }

                IReadOnlyList<string> assemblies;
                try
                {
                    assemblies = ParseAssemblies(File.ReadAllText(path));
                }
                catch (System.Exception)
                {
                    // 单个 link.xml 解析失败不应让整个门禁崩掉；构建期另有告警通道
                    continue;
                }

                foreach (string assembly in assemblies)
                {
                    if (!groups.TryGetValue(assembly, out List<string> files))
                    {
                        files = new List<string>();
                        groups[assembly] = files;
                    }

                    if (!files.Contains(path))
                    {
                        files.Add(path);
                    }
                }
            }

            var result = new List<AssemblyCoverage>();
            foreach (KeyValuePair<string, List<string>> pair in groups)
            {
                result.Add(new AssemblyCoverage(pair.Key, pair.Value));
            }

            return result;
        }

        /// <summary>是否为生效的 link.xml（非 .bak / .backup.txt 等）。</summary>
        public static bool IsEffectiveLinkXml(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            string fileName = Path.GetFileName(path);
            return string.Equals(fileName, "link.xml", System.StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>筛出无有效 link.xml 声明的程序集。</summary>
        public static IReadOnlyList<AssemblyCoverage> FindUncovered(
            IEnumerable<AssemblyCoverage> declarations,
            System.Func<string, bool> isEffective)
        {
            if (declarations == null)
            {
                throw new System.ArgumentNullException(nameof(declarations));
            }

            if (isEffective == null)
            {
                throw new System.ArgumentNullException(nameof(isEffective));
            }

            var uncovered = new List<AssemblyCoverage>();
            foreach (AssemblyCoverage declaration in declarations)
            {
                if (declaration == null)
                {
                    continue;
                }

                bool covered = declaration.DeclarationFiles != null &&
                               declaration.DeclarationFiles.Any(isEffective);
                if (!covered)
                {
                    uncovered.Add(declaration);
                }
            }

            return uncovered;
        }
    }
}
