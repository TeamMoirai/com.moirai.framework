#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// 静态分析器作用域的编辑器侧配置：写入 <c>.editorconfig</c> 的 <c>moirai_analyzed_assemblies</c>，仅编辑器编译。 
    /// </summary>
    /// <remarks>
    /// 分析器运行在编译器进程里、看不到 Unity 资产，<c>.editorconfig</c> 是唯一跨进程的编译期通道；本分组是它的编辑入口。 <br />
    /// 写入按标记块替换（幂等）；资产被改动时只在文件与设置不一致时同步，避免无谓重编译。 <br />
    /// 仅编辑器存在（<c>#if UNITY_EDITOR</c>）：Player 构建既不含字段也不含写文件逻辑。
    /// </remarks>
    public sealed partial class GameAppSettings
    {
        private const string ANALYZER_GROUP = "静态分析 [Analyzers]";
        private const string ANALYZER_BLOCK_HEADER = "# >>> Moirai analyzer scope（由 GameAppSettings 生成；改设置后点「应用到 .editorconfig」）";
        private const string ANALYZER_BLOCK_FOOTER = "# <<< Moirai analyzer scope";
        private const string EDITOR_CONFIG_FILE = ".editorconfig";

        /// <summary>默认分析范围：必须与分析器侧 <c>AnalyzerScope.DefaultAnalyzedAssemblies</c> 一致。</summary>
        private const string DEFAULT_ANALYZED_ASSEMBLIES = "Moirai.Atropos*";

        [BoxGroup(ANALYZER_GROUP, order: 100), DisableInPlayMode]
        [Tooltip("参与 Roslyn 分析的运行期程序集（分号或逗号分隔；条目以 * 结尾按前缀匹配）。\n" +
                 "加入自建程序集后 MA2003/MA6000/MA6001/MA6002 同样约束它们。\n" +
                 "分析器读 .editorconfig（编译期通道），改完点下方按钮写入。")]
        [SerializeField] private string[] m_AnalyzedAssemblies = { DEFAULT_ANALYZED_ASSEMBLIES };

        /// <summary>
        /// 把当前清单写入项目根 <c>.editorconfig</c>（标记块替换，幂等）。
        /// </summary>
        [BoxGroup(ANALYZER_GROUP), DisableInPlayMode, Button("应用到 .editorconfig")]
        [PropertyTooltip("写入 moirai_analyzed_assemblies 并触发一次重编译。")]
        internal void ApplyAnalyzerScopeToEditorConfig() => WriteAnalyzerScope(force: true);

        /// <summary>
        /// 资产被改动时按需同步（内容一致则不动文件，不触发重编译）。
        /// </summary>
        private void OnValidate() => WriteAnalyzerScope(force: false);

        private void WriteAnalyzerScope(bool force)
        {
            try
            {
                string path = Path.Combine(ProjectRoot, EDITOR_CONFIG_FILE);
                string existing = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
                string block = BuildBlock();

                if (!force && ExistingBlockEquals(existing, block))
                    return;

                string updated = ReplaceBlock(existing, block);
                if (string.Equals(updated, existing, StringComparison.Ordinal))
                    return;

                File.WriteAllText(path, updated, new UTF8Encoding(false));

                if (force)
                    LogUtility.Info("[Analyzer] 分析器作用域已写入 {0}：{1}", EDITOR_CONFIG_FILE, FormatEntries());
            }
            catch (Exception ex)
            {
                // 写配置失败不得影响设置资产的正常使用
                LogUtility.Warning("[Analyzer] 写入 {0} 失败：{1}", EDITOR_CONFIG_FILE, ex.Message);
            }
        }

        private static string ProjectRoot => Directory.GetParent(Application.dataPath)!.FullName;

        private string BuildBlock()
        {
            var sb = new StringBuilder();
            sb.AppendLine(ANALYZER_BLOCK_HEADER);
            sb.AppendLine("[*.cs]");
            sb.Append("moirai_analyzed_assemblies = ").AppendLine(FormatEntries());
            sb.Append(ANALYZER_BLOCK_FOOTER);
            return sb.ToString();
        }

        private string FormatEntries()
        {
            if (m_AnalyzedAssemblies == null || m_AnalyzedAssemblies.Length == 0)
                return DEFAULT_ANALYZED_ASSEMBLIES;

            var sb = new StringBuilder();
            for (int i = 0; i < m_AnalyzedAssemblies.Length; i++)
            {
                string entry = m_AnalyzedAssemblies[i]?.Trim();
                if (string.IsNullOrEmpty(entry))
                    continue;

                if (sb.Length > 0)
                    sb.Append(';');

                sb.Append(entry);
            }

            return sb.Length > 0 ? sb.ToString() : DEFAULT_ANALYZED_ASSEMBLIES;
        }

        private static bool ExistingBlockEquals(string existing, string block)
        {
            if (existing.Length == 0)
                return false;

            int start = existing.IndexOf(ANALYZER_BLOCK_HEADER, StringComparison.Ordinal);
            if (start < 0)
                return false;

            int end = existing.IndexOf(ANALYZER_BLOCK_FOOTER, start, StringComparison.Ordinal);
            if (end < 0)
                return false;

            end += ANALYZER_BLOCK_FOOTER.Length;
            return string.Equals(existing.Substring(start, end - start), block, StringComparison.Ordinal);
        }

        private static string ReplaceBlock(string existing, string block)
        {
            int start = existing.IndexOf(ANALYZER_BLOCK_HEADER, StringComparison.Ordinal);
            if (start >= 0)
            {
                int end = existing.IndexOf(ANALYZER_BLOCK_FOOTER, start, StringComparison.Ordinal);
                if (end >= 0)
                {
                    end += ANALYZER_BLOCK_FOOTER.Length;
                    return existing.Substring(0, start) + block + existing.Substring(end);
                }
            }

            if (existing.Length == 0)
                return block + Environment.NewLine;

            string separator = existing.EndsWith("\n", StringComparison.Ordinal)
                ? Environment.NewLine
                : Environment.NewLine + Environment.NewLine;

            return existing + separator + block + Environment.NewLine;
        }
    }
}
#endif
