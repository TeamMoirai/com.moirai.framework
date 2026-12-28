using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Debugger;
using UnityEngine;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 本地化服务外观（Facade）：统一的多语言静态访问入口；数据源后端经 <see cref="LocalizationServiceSettings"/> 选择。
    /// </summary>
    /// <remarks>
    /// 懒装配经 <c>GetHandlerFromSettings</c> 从 <see cref="LocalizationServiceSettings"/> 解析，未配置则回退 <c>CreateDefaultHandler</c>。 <br />
    /// 查询与切换一律经契约 <see cref="ILocalizationService"/> 转发，未注册时静默降级（安全默认值）。 <br />
    /// 预览与诊断读数经 <c>ILocalizationEngineAccess</c> 能力协商取引擎，门面不强转具体后端类型。 <br />
    /// 语言是否落存档只在本门面的显式切换入口决定：受理到的切换才写键，首启检测链给的语言没有写入路径。
    /// </remarks>
    [ProviderHandlerHost(typeof(ILocalizationService), typeof(ConfigTableLocalizationBackend))]
    public static partial class LocalizationService
    {
        #region 字段与事件 [FIELDS & EVENTS]

        /// <summary>兜底语言：认不出的语言设置、未随数据源发行的语言都落到它。</summary>
        public static readonly Language DefaultLanguage = Language.English;

        /// <summary>当语言改变时调用。</summary>
        public static event Action<Language> onLanguageChanged;

        // 运行期标记解析器方法组（静态缓存，Localize 每调用零委托分配）
        private static readonly LocalizationMarker.Resolver s_RuntimeResolver = ResolveForRuntime;

        // 「未初始化」一次性告警闸门
        private static bool s_WarnedNotInitialized;

        #endregion

        #region 生命周期钩子 [LIFECYCLE HOOKS]

        /// <summary>
        /// 从 <see cref="LocalizationServiceSettings"/> 解析本地化处理器（懒链 settings 来源；注册与缓存回填由生成代码完成）。
        /// </summary>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <c>CreateDefaultHandler</c>。</returns>
        private static ILocalizationService GetHandlerFromSettings() => LocalizationSettingsPolicy.ConfiguredHandler;

        /// <summary>
        /// 容器编排（后端 OnInit 经钩子调用）：语言事件中继、挂起本地化器回灌、调试面板。
        /// </summary>
        internal static void Internal_NotifyHandlerInitialized(ILocalizationService handler, IDebuggerService debugger)
        {
            // 同一实例可能被重复驱动初始化（引导重置、复活）：先摘再挂，中继只挂一次
            handler.onLanguageChanged -= RaiseLanguageChanged;
            handler.onLanguageChanged += RaiseLanguageChanged;
            Internal_ReplayPendingLocalizers();
            debugger.RegisterDebuggerWindow("Profiler/Localization", new LocalizationInformationWindow());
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
        /// 把处理器的语言变更广播中继到门面的静态事件。
        /// </summary>
        /// <remarks>
        /// 派发时读的是静态事件<em>此刻</em>的订阅表：不能把事件本身挂到处理器上，那样挂上去的只是初始化那一刻的委托快照， <br />
        /// 服务就绪之后才订阅的回调将永远收不到通知，摘除也摘不掉。 <br />
        /// 静态事件在关服时清空：订阅者的 <c>OnDisable</c> 再来摘除是空操作，不会抛出。 <br />
        /// 逐订阅者隔离：语言变更不在帧热路径上，<c>GetInvocationList</c> 的分配可以接受。
        /// </remarks>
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
                    // 一个订阅者抛出不得让排在后面的订阅者错过这次变更，也不冒泡到触发切换或查询的调用
                    LogUtility.Error(ex);
                }
            }
        }

        /// <summary>
        /// 复位一次性日志闸门。
        /// </summary>
        /// <remarks>编辑器关闭域重载时 <c>static</c> 跨会话存活，不复位会让一次性警告在第二次会话里彻底哑火。</remarks>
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
            // 订阅表指向的是上一会话的对象；不清会在第一次语言变更时调到已销毁的实例
            onLanguageChanged = null;
            ResetOneShotLogs();
        }
#endif

        #endregion

        #region 引擎访问 [ENGINE ACCESS]

        /// <summary>当前处理器的引擎（能力协商，不强转）；未注册或后端不带引擎时为 <c>null</c>。</summary>
        private static LocalizationEngine ActiveEngine => Internal_PeekHandler() is ILocalizationEngineAccess access ? access.Engine : null;

        /// <summary>读数用的引擎：已注册的处理器优先；没有注册那份时直读 Settings 里配置的实例的引擎（不装进容器、不触发初始化）。</summary>
        /// <remarks>任何平台都走这条回退，主要服务编辑器直读（预览、语言候选）；运行期在处理器注册之前读导出语言，读到的也是设置里配置的那份数据源。</remarks>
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

        #region 属性 [PROPERTIES]

        /// <summary>当前使用的本地化语言；未注册处理器时为 <see cref="Language.Unspecified"/>，已注册但数据未装载时为按检测链解析出的语言身份。</summary>
        /// <remarks>「已落实到哪一列」以 <see cref="IsDataLoaded"/> 为准；本属性不触发懒装载。</remarks>
        public static Language CurrentLanguage => Internal_PeekHandler()?.CurrentLanguage ?? Language.Unspecified;

        /// <summary>当前语言索引（未就绪时为 -1）。</summary>
        public static int CurrentLanguageIndex => Internal_PeekHandler()?.CurrentLanguageIndex ?? -1;

        /// <summary>本地化数据是否已就位（只读快照，不触发懒装载）。</summary>
        /// <remarks>本地化器据此区分「数据未就绪」（静默推迟注入，首载成功的语言切换会重注入）与「词条真缺失」（告警）。</remarks>
        public static bool IsDataLoaded => Internal_PeekHandler()?.IsDataLoaded ?? false;

        /// <summary>当前语言是否从右向左书写（未就绪为 <c>false</c>）。</summary>
        /// <remarks>仅 TMP 文本应用该方向（<c>TMP_Text.isRightToLeftText</c>）；UGUI Text 与 TextMesh 无 RTL 排版能力。</remarks>
        public static bool IsCurrentLanguageRightToLeft => Internal_PeekHandler()?.IsCurrentLanguageRightToLeft ?? false;

        #endregion

        #region 诊断 [DIAGNOSTICS]

        /// <summary>已加载词条数（未就绪时为 0）。</summary>
        public static int EntryCount => ActiveEngine?.EntryCount ?? 0;

        /// <summary>已加载语言数（未就绪时为 0）。</summary>
        public static int LoadedLanguageCount => ActiveEngine?.LanguageCount ?? 0;

        /// <summary>当前语言头内收录的语言，列序即语言列下标顺序；未就绪时为空。</summary>
        /// <remarks>语言真相源唯一：语言头随数据源自报，不存在第二份全局注册表。</remarks>
        public static IReadOnlyList<Language> LoadedLanguages => Internal_PeekHandler()?.LoadedLanguages ?? Array.Empty<Language>();

        /// <summary>常驻译文总字符数——常驻译文的规模下限（未就绪时为 0）。</summary>
        /// <remarks>UTF-16 每字符 2 字节，不含字符串对象头与字典开销。用于判断是否已到必须按语言拆包加载的量级。</remarks>
        public static long ResidentChars => ActiveEngine?.ResidentChars ?? 0;

        /// <summary>导出语言解析成的 <see cref="Language"/>，已去空码与去重码；数据源未自报时为空。</summary>
        /// <remarks>
        /// 与 <see cref="LoadedLanguages"/> 的分工：本属性答「数据源自报有哪几门语言」，装载前即可用； <br />
        /// 那份答「当前语言头内收录了哪几门」，装载后才有。返回共享实例，调用方禁止原地改写。
        /// </remarks>
        public static IReadOnlyList<Language> ExportedLanguages => ReadEngine?.ExportedLanguages ?? Array.Empty<Language>();

        /// <summary>最近一次检测链读数的来路（诊断与日志用；还没走过检测链时为空）。</summary>
        internal static string LastLanguageSource => ActiveEngine?.PreferredSource ?? LanguagePreference.Detect().Source;

        #endregion

        #region 语言管理 [LANGUAGE MANAGEMENT]

        /// <summary>
        /// 获取当前使用的语言。
        /// </summary>
        /// <param name="onlySupported">是否只获取数据源收录的语言，<c>false</c> 表示仅根据设置获取语言，不关心是否收录。</param>
        /// <param name="settingSource">该语言设置来自哪一路（CommandLine / EditorSetting / SavedSetting / SystemLanguage）。</param>
        public static Language GetCurrentLanguage(bool onlySupported, ref string settingSource)
        {
            var engine = ActiveEngine;
            var detected = engine != null ? engine.CapturePreference() : LanguagePreference.Detect();
            settingSource = detected.Source;
            return ToLanguage(detected.Raw, onlySupported);
        }

        /// <summary>
        /// 根据 Name 或 Code 获取语言。
        /// </summary>
        /// <param name="str">语言 Name 或 Code（不区分大小写）。</param>
        /// <param name="onlySupported">是否只获取当前语言头内收录的语言。</param>
        /// <returns>无法识别的输入、或 <paramref name="onlySupported"/> 为真且语言未收录时为 <see cref="DefaultLanguage"/>。</returns>
        /// <remarks>「是否收录」的唯一真相源是已装载的语言头：语言头未就绪时退化为身份解析直接放行。</remarks>
        public static Language ToLanguage(string str, bool onlySupported)
        {
            if (string.IsNullOrEmpty(str)) return DefaultLanguage;

            var engine = ActiveEngine;
            if (onlySupported && engine != null) return engine.ResolvePreference(str);

            return LanguageUtility.TryGetBuiltIn(str, out var language) ? language : DefaultLanguage;
        }

        /// <summary>
        /// 编辑器侧改了「编辑器语言」后让处理器重走一遍检测链；设置类不直接碰已注册的处理器。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void ApplyEditorLanguagePreference() => ActiveEngine?.RefreshPreference();

        /// <summary>
        /// 更改当前语言。
        /// </summary>
        /// <param name="language">例如：<see cref="Language.ChineseSimplified"/>。</param>
        /// <param name="logSource">是否打印设置来源。</param>
        public static void ChangeLanguage(Language language, bool logSource = false)
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            handler.ChangeLanguage(language, logSource);
            PersistAcceptedLanguage();
        }

        /// <summary>
        /// 更改当前语言。
        /// </summary>
        /// <param name="language">要切换的语言 Name 或 Code。</param>
        public static void ChangeLanguage(string language)
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            handler.ChangeLanguage(language);
            PersistAcceptedLanguage();
        }

        /// <summary>
        /// 更改当前语言。
        /// </summary>
        /// <param name="index">要切换的语言在语言头内的下标。</param>
        public static void ChangeLanguage(int index)
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            handler.ChangeLanguage(index);
            PersistAcceptedLanguage();
        }

        /// <summary>
        /// 把本轮显式切换受理到的语言记进配置项；没受理（语言没发行、重复选当前语言、切换在进行中）时不动配置项。
        /// </summary>
        /// <remarks>
        /// 只写键、不落盘：是否 flush 由设置界面在用户确认时统一决定，预览过又放弃的切换因此不会写进档。 <br />
        /// 持久化政策的写入点只有本门面这一处：直接调处理器的代码换语言但不改配置项。
        /// </remarks>
        private static void PersistAcceptedLanguage()
        {
            var accepted = ActiveEngine?.LastAcceptedLanguage;
            if (accepted != null) LocalizationSettingsPolicy.Save(accepted.Code);
        }

        /// <summary>
        /// 强制重载本地化词条（配置表热更、远程词库下发后调用；未就绪时为 no-op）。
        /// </summary>
        /// <remarks>
        /// 重载失败（数据源未就绪）保留上一份可用快照。 <br />
        /// 成功换批后自动重注入全部本地化器并广播语言变更；语言未变也会广播，词条内容可能已更新。
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ReloadTexts() => Internal_PeekHandler()?.ReloadTexts();

        /// <summary>
        /// 异步预加载本地化数据（启动期推荐调用，避免首查询承担装载）。
        /// </summary>
        /// <remarks>
        /// 幂等且在途去重：并发调用共享同一任务；已加载或处理器未就绪时立即完成。 <br />
        /// 装载在途期间同步查询按未就绪降级（返回 ID 原文），完成后自动重注入全部本地化器。
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask PreloadAsync() => Internal_PeekHandler()?.LoadAsync() ?? UniTask.CompletedTask;

        #endregion

        #region 文本查询 [TEXT QUERIES]

        /// <summary>
        /// 检查当前数据源是否有指定的文本 ID（未就绪时为 false）。
        /// </summary>
        /// <param name="id">文本 ID。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Has(string id) => Internal_PeekHandler()?.Has(id) ?? false;

        /// <summary>
        /// 单趟按 ID 取当前语言译文，缺译按口径追踪一次，不返回 ID 原文。
        /// </summary>
        /// <remarks>
        /// 本地化器与内联标记解析的「有则注、无则报」判断走这里，无需 <c>Has</c> + <c>GetTextFromId</c> 两趟查询； <br />
        /// 需要缺译露 key 的原文回显时用 <see cref="GetTextFromId(string,object[])"/>。
        /// </remarks>
        /// <param name="id">文本 ID。</param>
        /// <param name="text">命中的译文；缺失或服务未就绪时为 <c>null</c>。</param>
        /// <returns>取到译文时为 <c>true</c>；缺译或服务未就绪时为 <c>false</c>。</returns>
        public static bool TryGetTextFromId(string id, out string text)
        {
            var handler = Internal_PeekHandler();
            if (handler == null)
            {
                text = null;
                return false;
            }

            return handler.TryGetTextFromId(id, out text);
        }

        /// <summary>
        /// 根据文本 ID 获取本地化字符串（无格式化参数路径：不经 params 数组，零分配）。
        /// </summary>
        /// <param name="id">文本 ID。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetTextFromId(string id) => Internal_PeekHandler()?.GetTextFromId(id) ?? id;

        /// <summary>
        /// 根据文本 ID 获取本地化字符串并格式化（未就绪时返回 id 原文——保证 UI 可见键名而非空白）。
        /// </summary>
        /// <param name="id">文本 ID。</param>
        /// <param name="args">格式化实参。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetTextFromId(string id, params object[] args) => Internal_PeekHandler()?.GetTextFromId(id, args) ?? id;

        #endregion

        #region 多语言解析 [LOCALIZE RESOLVER]

        /// <summary>
        /// 返回本地化后的字符串：把 <b>{l10n:ID}</b>/<b>{i18n:ID}</b>/<b>{g11n:ID}</b> 标记替换为本地化条目。
        /// </summary>
        /// <remarks>
        /// 单遍扫描、无正则：无标记时零分配直返原串，有标记时经池化构建器一次拼装。 <br />
        /// 未解析的标记（ID 不存在或解析失败）原样保留。
        /// </remarks>
        /// <param name="format">使用本地化的字符串。</param>
        /// <list type="tabel">
        /// <item><term>l10n</term><description>本地化，Localization 缩写</description></item>
        /// <item><term>i18n</term><description>国际化，Internationalization 缩写</description></item>
        /// <item><term>g11n</term><description>全球化，Globalization 缩写</description></item>
        /// </list>
        public static string Localize(string format)
        {
            if (string.IsNullOrEmpty(format)) return format;

            if (!Application.isPlaying || IsValid) return LocalizationMarker.Replace(format, s_RuntimeResolver);

            if (!s_WarnedNotInitialized) LogUtility.Warning("{0} not initialized!", nameof(LocalizationService));
            s_WarnedNotInitialized = true;

            return format;
        }

        /// <summary>
        /// 运行期标记解析：直查（ID 物化一次进字典，不做索引/缓存），命中即取译文。
        /// </summary>
        private static string ResolveForRuntime(ReadOnlySpan<char> textId)
        {
            var id = textId.ToString();
            try
            {
                return TryGetTextFromId(id, out var text) ? text : null;
            }
            catch (Exception ex)
            {
                LogUtility.Fatal("Failed to resolve localization for ID: {0}. Error: {1}", id, ex);
                return null;
            }
        }

        #endregion

        #region 内部转发 [INTERNAL FORWARDING]

        /// <summary>
        /// 按 Name 或 Code 精确解析内置语言，不做默认语言兜底。
        /// </summary>
        /// <remarks>供配置项校验使用：<see cref="ToLanguage"/> 对无法识别的输入静默回落默认语言，会把写错的语言代码当成合法配置放过。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool TryGetBuiltInLanguage(string value, out Language language) => LanguageUtility.TryGetBuiltIn(value, out language);

        /// <summary>
        /// 把自报语言代码序列解析为语言序列，列序即输入序。
        /// </summary>
        /// <remarks>内置语言按 Name/Code 命中；认不出的代码按自定义语言直通。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static List<Language> ResolveLanguages(IReadOnlyList<string> codes) => LanguageUtility.Resolve(codes);

        /// <summary>
        /// 编辑器语言设置是否为「未选」哨兵：<c>Unspecified</c> 的 Name 与 Code 两种写法都算。
        /// </summary>
        /// <remarks>空值与认不出的写法判非哨兵，原样交给检测链解析；Name 与 Code 都判，是因为资产里落过两种写法。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool IsEditorLanguageUnspecified(string setting) => LanguagePreference.IsUnspecified(setting);

        /// <summary>
        /// 添加本地化器。
        /// </summary>
        /// <remarks>服务未就绪时入挂起队列（去重），初始化时回灌；就绪后直发处理器。</remarks>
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

        /// <summary>
        /// 移除本地化器。
        /// </summary>
        /// <remarks>命中挂起队列即取消尚未回灌的注册，否则委派处理器摘除。</remarks>
        internal static void RemoveLocalizer(LocalizerBase localizer)
        {
            if (localizer == null) return;
            if (LocalizerBase.UnregisterPendingLocalizer(localizer)) return;

            Internal_PeekHandler()?.RemoveLocalizer(localizer);
        }

        /// <summary>
        /// 回灌挂起队列中的本地化器（处理器初始化时调用；处理器未就绪时保留队列不丢注册）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void Internal_ReplayPendingLocalizers() => LocalizerBase.DrainPendingLocalizers(Internal_PeekHandler());

        #endregion
    }
}
