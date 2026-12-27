using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.ConfigTable;
using Moirai.Atropos.Debugger;
using UnityEngine;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 配置表数据源本地化后端（默认实现）：语言自报与各语言词条列读自 <see cref="ConfigTableService"/> 的多语言表。
    /// </summary>
    /// <remarks>
    /// 语言必须随表自报：自报为空即数据未就绪，引擎拒载并按节流重试，不回落任何全局注册表。 <br />
    /// 运行期经容器上下文取兄弟服务（依赖反转）；编辑器非播放态没有已注册的配置表后端，改读设置里配置的那份实例。 <br />
    /// 配置表后端只给整批（每键一行、列序即自报序）时按自报语言码切出对应的列。
    /// </remarks>
    [Serializable]
    [ServiceDependency(typeof(IDebuggerService), typeof(IConfigTableService))]
    [ProviderDisplay(title: "配置表数据源", description: "默认：语言代码与各语言词条列读自 ConfigTableService 多语言表")]
    [MovedFrom(true, "Moirai.Atropos.Localization", "Moirai.Atropos", "ConfigTableLocalizationHandler")]
    internal class ConfigTableLocalizationBackend : LocalizationBackend
    {
        /// <summary>配置表契约视图：经容器上下文解析兄弟服务，未入图实例（编辑器预览）返回 null 走未就绪降级。</summary>
        private IConfigTableService ConfigTables => Context?.GetService<IConfigTableService>();

        /// <summary>
        /// 语言自报：配置表自报什么就交出什么，非播放态也读得到。
        /// </summary>
        protected override IReadOnlyList<string> LoadLanguageCodes()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) return ConfigTableService.GetLocalizationLanguageCodesForEditor();
#endif
            return ConfigTables?.GetLocalizationLanguageCodes() ?? Array.Empty<string>();
        }

        /// <summary>
        /// 按语言取一列：配置表支持按语言取列时直接取，否则从整批里按自报语言码切列。
        /// </summary>
        /// <returns>数据未就绪、或整批列序对不上时为 <c>null</c>。</returns>
        protected override Dictionary<string, string> LoadLanguageColumn(string languageCode)
        {
            if (string.IsNullOrEmpty(languageCode)) return null;

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                return DeriveColumn(ConfigTableService.GetAllLocalizedStringsForEditor(), ConfigTableService.GetLocalizationLanguageCodesForEditor(), languageCode);
            }
#endif

            var tables = ConfigTables;
            if (tables == null) return null;
            if (tables.SupportsPerLanguageLocalizationLoad) return tables.GetLocalizedStringsByLanguage(languageCode);

            return DeriveColumn(tables.GetAllLocalizedStrings(), tables.GetLocalizationLanguageCodes(), languageCode);
        }

        /// <summary>
        /// 异步取列：读表并让出一帧，避免整表展开压在调用方的首查询帧上。
        /// </summary>
        /// <remarks>表字节已随资源服务预加载完毕，读表本身为纯内存展开。</remarks>
        protected override async UniTask<Dictionary<string, string>> LoadLanguageColumnAsync(string languageCode)
        {
            await UniTask.Yield();
            return LoadLanguageColumn(languageCode);
        }

        /// <summary>
        /// 从整批形态（每键一行、列序即自报序）里切出指定语言的列；任一行列数对不上时整列视为未就绪。
        /// </summary>
        /// <param name="rows">每键一行，列序即自报序。</param>
        /// <param name="codes">数据源自报的语言码序列。</param>
        /// <param name="languageCode">目标语言的 Code。</param>
        /// <returns>指定语言的列；语言没自报过或行宽对不上时为 <c>null</c>。</returns>
        internal static Dictionary<string, string> DeriveColumn(Dictionary<string, List<string>> rows, IReadOnlyList<string> codes, string languageCode)
        {
            if (rows == null || codes == null) return null;

            var index = LanguageUtility.IndexOfCode(codes, languageCode);
            if (index < 0) return null;

            var column = new Dictionary<string, string>(rows.Count, StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var cells = row.Value;
                if (cells == null || index >= cells.Count) return null;

                column[row.Key] = cells[index];
            }

            return column;
        }
    }
}
