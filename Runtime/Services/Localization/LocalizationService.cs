using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 本地化服务注册描述符与内部编排入口；用户面经 <see cref="GameApp.Localization"/> 访问。
    /// </summary>
    [ProviderHandlerHost(typeof(ILocalizationService), typeof(ConfigTableLocalizationBackend))]
    internal static partial class LocalizationService
    {
        #region 字段与事件 [FIELDS & EVENTS]

        /// <summary>兜底语言：认不出的语言设置、未随数据源发行的语言都落到它。</summary>
        internal static readonly Language DefaultLanguage = Language.English;

        /// <summary>当语言改变时调用。</summary>
        public static event Action<Language> onLanguageChanged;

        // 「未初始化」一次性告警闸门
        private static bool s_WarnedNotInitialized;

        #endregion

        #region 生命周期钩子 [LIFECYCLE HOOKS]

        /// <summary>
        /// 从 <see cref="LocalizationServiceSettings"/> 解析本地化处理器。
        /// </summary>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <c>CreateDefaultHandler</c>。</returns>
        private static ILocalizationService GetHandlerFromSettings() => LocalizationSettingsPolicy.ConfiguredHandler;

        /// <summary>
        /// 容器编排（后端 OnInit 经钩子调用）：语言事件中继、挂起本地化器回灌。
        /// </summary>
        internal static void Internal_NotifyHandlerInitialized(ILocalizationService handler)
        {
            // 同一实例可能被重复驱动初始化（引导重置、复活）：先摘再挂，中继只挂一次
            handler.onLanguageChanged -= RaiseLanguageChanged;
            handler.onLanguageChanged += RaiseLanguageChanged;
            Internal_ReplayPendingLocalizers();
        }

        /// <summary>
        /// 容器收尾（后端 OnShutdown 经钩子调用）：摘语言事件中继并清静态悬挂状态。
        /// </summary>
        internal static void Internal_NotifyHandlerShuttingDown(ILocalizationService handler)
        {
            if (handler != null) handler.onLanguageChanged -= RaiseLanguageChanged;
            onLanguageChanged = null;
            LocalizerBase.ClearPendingLocalizers();
            ResetOneShotLogs();
        }

        /// <summary>
        /// 把处理器的语言变更广播中继到静态事件，逐订阅者隔离。
        /// </summary>
        private static void RaiseLanguageChanged(Language language)
        {
            var handlers = onLanguageChanged;
            if (handlers == null) return;

            var invocationList = handlers.GetInvocationList();
            for (var i = 0; i < invocationList.Length; i++)
            {
                try
                {
                    ((Action<Language>)invocationList[i]).Invoke(language);
                }
                catch (Exception ex)
                {
                    LogUtility.Error(ex);
                }
            }
        }

        private static void ResetOneShotLogs()
        {
            s_WarnedNotInitialized = false;
        }

#if UNITY_EDITOR
        /// <summary>
        /// 重置静态状态：兼容关闭 Domain Reload 的编辑器工作流（进入 Play 时清空上一会话残留）。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            onLanguageChanged = null;
            ResetOneShotLogs();
        }
#endif

        #endregion

        #region 引擎访问 [ENGINE ACCESS]

        /// <summary>当前处理器的引擎（能力协商，不强转）；未注册或后端不带引擎时为 <c>null</c>。</summary>
        internal static LocalizationEngine ActiveEngine => Internal_PeekHandler() is ILocalizationEngineAccess access ? access.Engine : null;

        /// <summary>读数用的引擎：已注册的处理器优先；没有注册那份时直读 Settings 里配置的实例的引擎（不装进容器、不触发初始化）。</summary>
        private static LocalizationEngine ReadEngine
        {
            get
            {
                var active = ActiveEngine;
                if (active != null) return active;

                return LocalizationSettingsPolicy.ConfiguredHandler is ILocalizationEngineAccess configured ? configured.Engine : null;
            }
        }

        #endregion

        #region 诊断 [DIAGNOSTICS]

        /// <summary>已加载词条数（未就绪时为 0）。</summary>
        public static int EntryCount => ActiveEngine?.EntryCount ?? 0;

        /// <summary>已加载语言数（未就绪时为 0）。</summary>
        public static int LoadedLanguageCount => ActiveEngine?.LanguageCount ?? 0;

        /// <summary>当前语言头内收录的语言，列序即语言列下标顺序；未就绪时为空。</summary>
        public static IReadOnlyList<Language> LoadedLanguages => Internal_PeekHandler()?.LoadedLanguages ?? Array.Empty<Language>();

        /// <summary>常驻译文总字符数（未就绪时为 0）。</summary>
        public static long ResidentChars => ActiveEngine?.ResidentChars ?? 0;

        /// <summary>导出语言解析成的 <see cref="Language"/>；数据源未自报时为空。</summary>
        public static IReadOnlyList<Language> ExportedLanguages => ReadEngine?.ExportedLanguages ?? Array.Empty<Language>();

        /// <summary>最近一次检测链读数的来路（诊断与日志用；还没走过检测链时为空）。</summary>
        internal static string LastLanguageSource => ActiveEngine?.PreferredSource ?? LanguagePreference.Detect().Source;

        #endregion

        #region 语言管理 [LANGUAGE MANAGEMENT]

        /// <summary>
        /// 编辑器侧改了「编辑器语言」后让处理器重走一遍检测链。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void ApplyEditorLanguagePreference() => ActiveEngine?.RefreshPreference();

        /// <summary>
        /// 把本轮显式切换受理到的语言记进配置项；没受理时不动配置项。
        /// </summary>
        /// <remarks>只写键、不落盘：是否 flush 由设置界面在用户确认时统一决定。</remarks>
        internal static void PersistAcceptedLanguage()
        {
            var accepted = ActiveEngine?.LastAcceptedLanguage;
            if (accepted != null) LocalizationSettingsPolicy.Save(accepted.Code);
        }

        /// <summary>
        /// 根据 Name 或 Code 获取语言。
        /// </summary>
        internal static Language ToLanguage(string str, bool onlySupported)
        {
            if (string.IsNullOrEmpty(str)) return DefaultLanguage;

            var engine = ActiveEngine;
            if (onlySupported && engine != null) return engine.ResolvePreference(str);

            return LanguageUtility.TryGetBuiltIn(str, out var language) ? language : DefaultLanguage;
        }

        /// <summary>
        /// 获取当前使用的语言（诊断/启动期用）。
        /// </summary>
        internal static Language GetCurrentLanguage(bool onlySupported, ref string settingSource)
        {
            var engine = ActiveEngine;
            var detected = engine != null ? engine.CapturePreference() : LanguagePreference.Detect();
            settingSource = detected.Source;
            return ToLanguage(detected.Raw, onlySupported);
        }

        #endregion

        #region 内部转发 [INTERNAL FORWARDING]

        /// <summary>按 Name 或 Code 精确解析内置语言，不做默认语言兜底。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool TryGetBuiltInLanguage(string value, out Language language) => LanguageUtility.TryGetBuiltIn(value, out language);

        /// <summary>把自报语言代码序列解析为语言序列，列序即输入序。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static List<Language> ResolveLanguages(IReadOnlyList<string> codes) => LanguageUtility.Resolve(codes);

        /// <summary>编辑器语言设置是否为「未选」哨兵。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool IsEditorLanguageUnspecified(string setting) => LanguagePreference.IsUnspecified(setting);

        /// <summary>添加本地化器（未就绪时入挂起队列）。</summary>
        internal static void AddLocalizer(LocalizerBase localizer)
        {
            if (localizer == null) return;

            var handler = Internal_PeekHandler();
            if (handler != null)
            {
                handler.AddLocalizer(localizer);
                return;
            }

            LocalizerBase.RegisterPendingLocalizer(localizer);
        }

        /// <summary>移除本地化器。</summary>
        internal static void RemoveLocalizer(LocalizerBase localizer)
        {
            if (localizer == null) return;
            if (LocalizerBase.UnregisterPendingLocalizer(localizer)) return;

            Internal_PeekHandler()?.RemoveLocalizer(localizer);
        }

        /// <summary>回灌挂起队列中的本地化器。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void Internal_ReplayPendingLocalizers() => LocalizerBase.DrainPendingLocalizers(Internal_PeekHandler());

        #endregion
    }
}
