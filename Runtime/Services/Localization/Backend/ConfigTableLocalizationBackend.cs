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
    /// 配置表数据源本地化后端（默认实现）：语言自报与各语言词条列读自配置表后端的多语言能力。
    /// </summary>
    /// <remarks>
    /// 配置表后端按能力协商：提供 <see cref="IConfigTableLocalizationCapability"/> 才有数据可读，不提供即数据未就绪，引擎按节流重试。 <br />
    /// 运行期经容器上下文取兄弟服务（依赖反转）；编辑器非播放态没有已注册的配置表后端，改走配置表门面的编辑器直读入口。
    /// </remarks>
    [Serializable]
    [ServiceDependency(typeof(IDebuggerService), typeof(IConfigTableService))]
    [ProviderDisplay(title: "配置表数据源", description: "默认：语言代码与各语言词条列读自配置表后端的多语言能力")]
    [MovedFrom(true, "Moirai.Atropos.Localization", "Moirai.Atropos", "ConfigTableLocalizationHandler")]
    internal class ConfigTableLocalizationBackend : LocalizationBackend
    {
        /// <summary>
        /// 配置表的多语言能力：运行期经容器上下文解析兄弟服务，非播放态走编辑器直读；取不到时为 <c>null</c>（按未就绪降级）。
        /// </summary>
        private IConfigTableLocalizationCapability ConfigLocalization
        {
            get
            {
#if UNITY_EDITOR
                if (!Application.isPlaying) return ConfigTableService.LocalizationCapabilityForEditor;
#endif
                return Context?.GetService<IConfigTableService>() as IConfigTableLocalizationCapability;
            }
        }

        /// <summary>
        /// 语言自报：配置表自报什么就交出什么，非播放态也读得到。
        /// </summary>
        protected override IReadOnlyList<string> LoadLanguageCodes()
            => ConfigLocalization?.GetLocalizationLanguageCodes() ?? Array.Empty<string>();

        /// <summary>
        /// 按语言取一列词条。
        /// </summary>
        /// <returns>配置表后端不提供多语言能力、或该语言取不到时为 <c>null</c>。</returns>
        protected override Dictionary<string, string> LoadLanguageColumn(string languageCode)
            => string.IsNullOrEmpty(languageCode) ? null : ConfigLocalization?.GetLocalizedStringsByLanguage(languageCode);

        /// <summary>
        /// 异步取列：让出一帧后走同步口，避免读表压在调用方的首查询帧上。
        /// </summary>
        /// <remarks>表字节已随资源服务预加载完毕，读表本身为纯内存展开。</remarks>
        protected override async UniTask<Dictionary<string, string>> LoadLanguageColumnAsync(string languageCode)
        {
            await UniTask.Yield();
            return LoadLanguageColumn(languageCode);
        }
    }
}
