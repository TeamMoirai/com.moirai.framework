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
