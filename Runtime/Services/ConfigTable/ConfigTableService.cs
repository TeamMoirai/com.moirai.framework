using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Asset;
using UnityEngine;

namespace Moirai.Atropos.ConfigTable
{
    /// <summary>
    /// 配置表服务外观（Facade）：按能力协商向已注册的配置表后端取数。
    /// </summary>
    /// <remarks>
    /// 容器是唯一事实源：设置选出的后端作为 <see cref="IConfigTableService"/> 契约服务注册进 <see cref="GameServices"/>。 <br />
    /// 后端声明了什么能力就协商什么（<see cref="IConfigTableSpriteCapability"/> / <see cref="IConfigTableUIWindowCapability"/>）， <br />
    /// 能力缺失时降级并只提示一次，拿到带能力的后端后闸门复位；未注册后端时同样只提示一次。 <br />
    /// 懒装配优先从设置解析（<c>GetHandlerFromSettings</c> 直读 <see cref="ConfigTableServiceSettings"/>），未配置则回退 <see cref="CreateDefaultHandler"/>。 <br />
    /// <see cref="Handler"/> 由 <c>ProviderHandlerHostGenerator</c> 源生成，懒加载 + 绑定即注册。
    /// </remarks>
    [ProviderHandlerHost(typeof(IConfigTableService), typeof(DefaultConfigTableBackend))]
    internal static partial class ConfigTableService
    {
        // 一次性诊断闸门：能力缺失只提示一次（s_Warned* 是门面文件允许的唯一一类可写静态字段）
        private static bool s_WarnedNoSpriteCapability;
        private static bool s_WarnedNoWindowCapability;

        /// <summary>
        /// 从设置解析配置表后端（懒链 settings 来源；注册由生成代码完成，读面经缓存可见）。
        /// </summary>
        /// <returns>settings 中配置的后端；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static IConfigTableService GetHandlerFromSettings() => ConfigTableServiceSettings.ConfigTableServiceHandler;

        #region 配置表查询 [CONFIG QUERIES]

        /// <summary>
        /// 根据 ID 从配置表加载图标。
        /// </summary>
        /// <param name="id">配置 ID。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>无可用后端或不提供图标能力时为 <c>null</c>，并只提示一次；编辑器非播放态在服务未注册时走设置里配置的后端预览。</returns>
        public static UniTask<Sprite> LoadSpriteByID(string id, CancellationToken cancellationToken = default)
        {
            IConfigTableService handler = Internal_PeekHandler();
#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                handler = PreviewHandler;
            }
#endif
            if (handler is IConfigTableSpriteCapability sprites)
            {
                s_WarnedNoSpriteCapability = false;
                return sprites.LoadSpriteByID(id, cancellationToken);
            }

            WarnMissingCapabilityOnce(ref s_WarnedNoSpriteCapability, "sprite", id);
            return UniTask.FromResult<Sprite>(null);
        }

        /// <summary>
        /// 根据 ID 从配置表获取窗口资产地址。
        /// </summary>
        /// <param name="id">窗口 ID。</param>
        /// <returns>后端未注册、不提供窗口地址能力或表内没有该窗口时为 <c>null</c>；前两种情况只提示一次。</returns>
        public static string GetUIWindowLocation(string id)
        {
            if (Internal_PeekHandler() is IConfigTableUIWindowCapability windows)
            {
                s_WarnedNoWindowCapability = false;
                return windows.TryGetUIWindowLocation(id, out var location) ? location : null;
            }

            WarnMissingCapabilityOnce(ref s_WarnedNoWindowCapability, "window-location", id);
            return null;
        }

        /// <summary>
        /// 后端未注册或不提供所需能力时提示一次。
        /// </summary>
        /// <param name="gate">该能力的一次性闸门。</param>
        /// <param name="capability">能力名（日志用）。</param>
        /// <param name="id">查询用的 ID。</param>
        private static void WarnMissingCapabilityOnce(ref bool gate, string capability, string id)
        {
            if (gate) return;

            gate = true;
            LogUtility.Warning("ConfigTable backend provides no {0} capability (not registered, or config not generated): '{1}' resolves to nothing.",
                capability, id);
        }

        #endregion

#if UNITY_EDITOR
        #region 编辑器直读 [EDITOR DIRECT READ]

        /// <summary>编辑器直读用的后端：运行期已注册那份优先，未注册时直读 <see cref="ConfigTableServiceSettings"/> 里配置的实例。</summary>
        /// <remarks>
        /// 不装进容器、不调 <c>Internal_Init</c>，编辑器直读因此不需要服务世界。 <br />
        /// 窗口地址/多语言等运行期查询只认已注册的后端，非播放态恒为降级值，预览不可走它们（会把已生成的工程报成"表未生成"）； <br />
        /// 图标入口在编辑器非播放态额外走本预览后端，避免未注册时直接返回 <c>null</c>。
        /// </remarks>
        private static IConfigTableService PreviewHandler => Internal_PeekHandler() ?? GetHandlerFromSettings();

        /// <summary>编辑器直读用的多语言能力；后端未配置或不提供该能力时为 <c>null</c>。</summary>
        internal static IConfigTableLocalizationCapability LocalizationCapabilityForEditor
            => PreviewHandler as IConfigTableLocalizationCapability;

        /// <summary>
        /// 编辑器直读：数据源自报的语言码序列。
        /// </summary>
        /// <returns>未就绪时为空列表（不为 <c>null</c>）。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static IReadOnlyList<string> GetLocalizationLanguageCodesForEditor()
            => LocalizationCapabilityForEditor?.GetLocalizationLanguageCodes() ?? Array.Empty<string>();

        /// <summary>
        /// 编辑器直读：按语言取一列词条（key → 译文）。
        /// </summary>
        /// <param name="languageCode"><see cref="GetLocalizationLanguageCodesForEditor"/> 自报的语言码。</param>
        /// <returns>后端不提供多语言能力或该语言取不到时为 <c>null</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Dictionary<string, string> GetLocalizedStringsByLanguageForEditor(string languageCode)
            => LocalizationCapabilityForEditor?.GetLocalizedStringsByLanguage(languageCode);

        #endregion
#endif

        #region 静态复位 [STATIC RESET]

#if UNITY_EDITOR
        /// <summary>
        /// 重置静态状态：兼容关闭 Domain Reload 的编辑器工作流（进入 Play 时清空上一会话的一次性闸门）。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_WarnedNoSpriteCapability = false;
            s_WarnedNoWindowCapability = false;
        }
#endif

        #endregion
    }
}
