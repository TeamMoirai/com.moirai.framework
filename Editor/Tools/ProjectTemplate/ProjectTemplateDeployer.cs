using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.Editor
{
    /// <summary>
    /// 目标已存在文件的处理策略。
    /// </summary>
    public enum ETemplateConflictPolicy
    {
        /// <summary>保留现有文件，只补缺失项（默认，最安全）。</summary>
        Skip = 0,

        /// <summary>用模板覆盖现有文件。</summary>
        Overwrite = 1,

        /// <summary>先把现有文件备份为 <c>*.bak</c>，再覆盖。</summary>
        Backup = 2,
    }

    /// <summary>
    /// 一次部署的计划：只描述将要发生什么，不落盘，供预览与确认。
    /// </summary>
    public sealed class ProjectTemplatePlan
    {
        /// <summary>目标不存在、将被新增的文件（Unity 路径，含 .meta）。</summary>
        public readonly List<string> Added = new List<string>();

        /// <summary>目标已存在、将被覆盖的文件。</summary>
        public readonly List<string> Updated = new List<string>();

        /// <summary>目标已存在、按策略保留的文件。</summary>
        public readonly List<string> Skipped = new List<string>();

        /// <summary>计划失败原因（源目录缺失等）；非空时其余集合无意义。</summary>
        public string Error { get; internal set; }

        /// <summary>是否可直接部署（无错误且确有变更）。</summary>
        public bool HasWork => string.IsNullOrEmpty(Error) && (Added.Count > 0 || Updated.Count > 0);
    }

    /// <summary>
    /// 工程模板部署：把 <c>Templates~/@Requirements</c> 落到 <c>Assets/</c>，并按清单支持重入与增量补充。
    /// </summary>
    /// <remarks>
    /// 只读计划与写盘分离：窗口先 <see cref="Plan"/> 预览，再由用户确认 <see cref="Deploy"/>。 <br />
    /// 部署清单写在 <c>ProjectSettings/MoiraiFrameworkTemplate.json</c>（不在 Assets 内，不产生 .meta）， <br />
    /// 记录包版本、时间与文件列表，供后续「模板有更新」的差异判断。
    /// </remarks>
    public static class ProjectTemplateDeployer
    {
        /// <summary>模板源目录（<c>~</c> 后缀，Unity 不导入）。</summary>
        public const string TEMPLATE_ROOT = "Packages/com.moirai.framework/Templates~/@Requirements";

        /// <summary>部署清单路径（相对工程根）。</summary>
        public const string MANIFEST_PATH = "ProjectSettings/MoiraiFrameworkTemplate.json";

        /// <summary>默认落点：工程 Assets 根。</summary>
        public const string DEFAULT_DEST_ROOT = "Assets";

        /// <summary>
        /// 生成部署计划（不落盘）。
        /// </summary>
        /// <param name="policy">目标已存在文件的处理策略。</param>
        public static ProjectTemplatePlan Plan(ETemplateConflictPolicy policy)
            => Plan(TEMPLATE_ROOT, DEFAULT_DEST_ROOT, policy);

        /// <summary>
        /// 以指定源/目标生成部署计划（测试与预览用）。
        /// </summary>
        /// <param name="sourceRoot">模板源目录（Unity 相对或绝对路径）。</param>
        /// <param name="destRoot">目标根（Unity 相对路径，通常为 <c>Assets</c>）。</param>
        /// <param name="policy">冲突策略。</param>
        public static ProjectTemplatePlan Plan(string sourceRoot, string destRoot, ETemplateConflictPolicy policy)
        {
            var plan = new ProjectTemplatePlan();

            string sourceFull = ToFullPath(sourceRoot);
            if (!Directory.Exists(sourceFull))
            {
                plan.Error = $"模板源目录不存在：{sourceRoot}";
                return plan;
            }

            foreach (string file in Directory.EnumerateFiles(sourceFull, "*", SearchOption.AllDirectories))
            {
                string relative = ToUnityRelative(file.Substring(sourceFull.Length));
                if (relative.Length == 0)
                {
                    continue;
                }

                string destination = destRoot.TrimEnd('/') + "/" + relative;
                if (!File.Exists(ToFullPath(destination)))
                {
                    plan.Added.Add(destination);
                }
                else if (policy == ETemplateConflictPolicy.Skip)
                {
                    plan.Skipped.Add(destination);
                }
                else
                {
                    plan.Updated.Add(destination);
                }
            }

            plan.Added.Sort(StringComparer.Ordinal);
            plan.Updated.Sort(StringComparer.Ordinal);
            plan.Skipped.Sort(StringComparer.Ordinal);
            return plan;
        }

        /// <summary>
        /// 执行部署：先写新增，再按策略处理冲突项，最后写清单并刷新资源库。
        /// </summary>
        /// <param name="plan">由 <see cref="Plan(ETemplateConflictPolicy)"/> 生成的计划。</param>
        /// <param name="sourceRoot">模板源目录。</param>
        /// <param name="destRoot">目标根。</param>
        /// <param name="policy">冲突策略（需与计划生成时一致）。</param>
        /// <returns>实际写入的文件数。</returns>
        public static int Deploy(ProjectTemplatePlan plan, string sourceRoot, string destRoot, ETemplateConflictPolicy policy)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (!string.IsNullOrEmpty(plan.Error)) throw new InvalidOperationException(plan.Error);

            string sourceFull = ToFullPath(sourceRoot);
            var written = new List<string>(plan.Added.Count + plan.Updated.Count);

            try
            {
                foreach (string destination in plan.Added)
                {
                    CopyOne(sourceFull, destRoot, destination, overwrite: false, policy);
                    written.Add(destination);
                }

                if (policy != ETemplateConflictPolicy.Skip)
                {
                    foreach (string destination in plan.Updated)
                    {
                        CopyOne(sourceFull, destRoot, destination, overwrite: true, policy);
                        written.Add(destination);
                    }
                }
            }
            finally
            {
                // 中途失败也要把已写部分记进清单：否则下次预览会把已部署文件当成用户改动
                if (written.Count > 0)
                {
                    WriteManifest(written);
                }

                AssetDatabase.Refresh();
            }

            return written.Count;
        }

        private static void CopyOne(string sourceFull, string destRoot, string destination,
            bool overwrite, ETemplateConflictPolicy policy)
        {
            string relative = destination.Substring(destRoot.TrimEnd('/').Length).TrimStart('/');
            string source = Path.Combine(sourceFull, relative.Replace('/', Path.DirectorySeparatorChar));
            string target = ToFullPath(destination);

            string directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (overwrite && policy == ETemplateConflictPolicy.Backup && File.Exists(target))
            {
                File.Copy(target, target + ".bak", overwrite: true);
            }

            File.Copy(source, target, overwrite);
        }

        /// <summary>
        /// 写部署清单（工程根下的 ProjectSettings，不产生 .meta）。
        /// </summary>
        private static void WriteManifest(List<string> files)
        {
            var manifest = new TemplateManifest
            {
                packageVersion = ReadPackageVersion(),
                deployedUtc = DateTime.UtcNow.ToString("O"),
                files = files.ToArray(),
            };

            string path = Path.Combine(ProjectRoot, MANIFEST_PATH);
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, JsonUtility.ToJson(manifest, true), new UTF8Encoding(false));
        }

        private static string ReadPackageVersion()
        {
            try
            {
                string packageJson = Path.Combine(ProjectRoot,
                    "Packages/com.moirai.framework/package.json".Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(packageJson))
                {
                    return "unknown";
                }

                string text = File.ReadAllText(packageJson);
                int index = text.IndexOf("\"version\"", StringComparison.Ordinal);
                if (index < 0)
                {
                    return "unknown";
                }

                int colon = text.IndexOf(':', index);
                int firstQuote = text.IndexOf('"', colon + 1);
                int secondQuote = text.IndexOf('"', firstQuote + 1);
                return firstQuote >= 0 && secondQuote > firstQuote
                    ? text.Substring(firstQuote + 1, secondQuote - firstQuote - 1)
                    : "unknown";
            }
            catch (Exception)
            {
                return "unknown";
            }
        }

        /// <summary>工程根（<c>Assets</c> 的上一级）。</summary>
        private static string ProjectRoot =>
            Directory.GetParent(Application.dataPath)?.FullName ?? Directory.GetCurrentDirectory();

        private static string ToFullPath(string unityPath)
        {
            string normalized = unityPath.Replace('\\', '/');
            return Path.IsPathRooted(normalized)
                ? normalized.Replace('/', Path.DirectorySeparatorChar)
                : Path.Combine(ProjectRoot, normalized.Replace('/', Path.DirectorySeparatorChar));
        }

        private static string ToUnityRelative(string suffix)
            => suffix.Replace('\\', '/').TrimStart('/');

        /// <summary>部署清单的序列化模型。</summary>
        [Serializable]
        private sealed class TemplateManifest
        {
            public string packageVersion;
            public string deployedUtc;
            public string[] files;
        }
    }
}
