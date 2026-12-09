using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.ConfigTable;
using Moirai.Atropos.Debugger;
using UnityEngine;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 本地化服务外观（Facade）：统一的多语言静态访问入口；数据源后端经 <see cref="LocalizationServiceSettings"/> 选择。
    /// </summary>
    /// <remarks>
    /// 懒装配经 <c>GetHandlerFromSettings</c> 从 <see cref="LocalizationServiceSettings"/> 解析， <br />
    /// 未配置则回退 <see cref="CreateDefaultHandler"/>。 <br />
    /// 全部 API 经 <c>Internal_PeekHandler()?.</c> 静默降级：未注册或未初始化时返回安全默认值。
    /// <c>Handler</c> 属性由 <c>ProviderHandlerHostGenerator</c> 源生成器生成（线程安全懒加载）。
    /// </remarks>
    [ProviderHandlerHost(typeof(ILocalizationService), typeof(ConfigTableLocalizationBackend))]
    public static partial class LocalizationService
    {
        #region 生命周期钩子 [LIFECYCLE HOOKS]

        /// <summary>
        /// 从 <see cref="LocalizationServiceSettings"/> 解析本地化处理器（懒链 settings 来源；注册与缓存回填由生成代码完成）。
        /// </summary>
        /// <remarks>拿到实例即交接语言偏好：处理器在被查语言之前必须先有检测链读数。</remarks>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static ILocalizationService GetHandlerFromSettings()
        {
            var handler = LocalizationServiceSettings.LocalizationBackend;
            HandPreferenceTo(handler);
            return handler;
        }

        /// <summary>
        /// 容器编排（后端 OnInit 经 Manager 钩子调用）：语言事件订阅、挂起本地化器回灌、调试面板。
        /// </summary>
        internal static void OnHandlerInitialized(ILocalizationService handler, IDebuggerService debugger)
        {
            handler.onLanguageChanged += onLanguageChanged;
            ReplayPendingLocalizers();
            debugger.RegisterDebuggerWindow("Profiler/Localization", new LocalizationInformationWindow());
        }

        /// <summary>
        /// 容器收尾（后端 OnShutdown 经 Manager 钩子调用）：摘语言事件订阅并清静态悬挂状态。
        /// </summary>
        internal static void OnHandlerShuttingDown(ILocalizationService handler)
        {
            if (handler != null) handler.onLanguageChanged -= onLanguageChanged;
            onLanguageChanged = null;
            LocalizerBase.ClearPendingLocalizers();
            ResetOneShotLogs();
        }

        #endregion

        #region 属性 [PROPERTIES]
		
        /// <summary>当前使用的本地化语言（未就绪时为 <see cref="Language.Unspecified"/>）。</summary>
        public static Language CurrentLanguage => Internal_PeekHandler()?.CurrentLanguage ?? Language.Unspecified;

        /// <summary>当前语言索引（未就绪时为 -1）。</summary>
        public static int CurrentLanguageIndex => Internal_PeekHandler()?.CurrentLanguageIndex ?? -1;

        #endregion

        #region 诊断 [DIAGNOSTICS]

        /// <summary>已加载词条数（未就绪时为 0）。</summary>
        public static int EntryCount => Internal_PeekHandler()?.EntryCount ?? 0;

        /// <summary>已加载语言数（未就绪时为 0）。</summary>
        public static int LoadedLanguageCount => Internal_PeekHandler()?.LanguageCount ?? 0;

        /// <summary>当前批内收录的语言，列序即批内列下标顺序；未就绪时为空。</summary>
        /// <remarks>语言真相源唯一：语言头随批自报，不存在第二份全局注册表。</remarks>
        public static IReadOnlyList<Language> LoadedLanguages => Internal_PeekHandler()?.LoadedLanguages ?? Array.Empty<Language>();

        /// <summary>全部语言列的译文总字符数——常驻译文的规模下限（未就绪时为 0）。</summary>
        /// <remarks>UTF-16 每字符 2 字节，不含字符串对象头与字典开销。
        /// 用于判断是否已到必须按语言拆包加载的量级。</remarks>
        public static long ResidentChars => Internal_PeekHandler()?.ResidentChars ?? 0;

        /// <summary>已登记的运行时覆盖层数量。</summary>
        public static int StringOverlayLayerCount => Internal_PeekHandler()?.StringOverlayLayerCount ?? 0;

        /// <summary>本地化数据是否已加载完成（只读快照，不触发懒加载）。</summary>
        /// <remarks>本地化器据此区分「数据未就绪」（静默推迟注入，首载成功的语言切换会重注入）与「词条真缺失」（报错）。</remarks>
        public static bool IsDataLoaded => Internal_PeekHandler()?.IsDataLoaded ?? false;

        /// <summary>当前语言是否从右向左书写（未就绪为 <c>false</c>）。</summary>
        /// <remarks>仅 TMP 文本应用该方向（<c>TMP_Text.isRightToLeftText</c>）；UGUI Text 与 TextMesh 无 RTL 排版能力。</remarks>
        public static bool IsCurrentLanguageRightToLeft => Internal_PeekHandler()?.IsCurrentLanguageRightToLeft ?? false;

        #endregion

        #region 事件 [EVENTS]

        /// <summary>当语言改变时调用。</summary>
        public static event Action<Language> onLanguageChanged;

        #endregion

        #region 语言管理 [LANGUAGE MANAGEMENT]

        /// <summary>
        /// 获取当前使用的语言。
        /// </summary>
        /// <param name="onlySupported">是否只获取支持的语言，<c>false</c>表示仅根据设置获取语言，不关心本地化是否支持。</param>
        /// <param name="settingSource">该语言设置自。</param>
        public static Language GetCurrentLanguage(bool onlySupported, ref string settingSource)
        {
            var (raw, source) = CapturePreference();
            settingSource = source;
            return ToLanguage(raw, onlySupported);
        }

        /// <summary>最近一次检测链读数的来路（诊断与日志用；还没走过检测链时为空）。</summary>
        internal static string LastLanguageSource { get; private set; }

#if UNITY_EDITOR
        /// <summary>
        /// 重置静态状态：兼容关闭 Domain Reload 的编辑器工作流（进入 Play 时清空上一会话残留）。
        /// </summary>
        /// <remarks>
        /// 检测链来路归 null（下次走检测链重新记录），一次性日志闸门经 <see cref="ResetOneShotLogs"/> 归位——
        /// Helper 与本文件是同一个 partial 类，闸门复位不必另起一份字段赋值。
        /// </remarks>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            LastLanguageSource = null;
            ResetOneShotLogs();
        }
#endif

        /// <summary>
        /// 走一遍检测链取「用户要哪门语言」，并把来路记进 <see cref="LastLanguageSource"/>。
        /// </summary>
        /// <remarks>
        /// 只出原值与来源、不判可用性：可用语言的真相源是数据源自报的那批列，判定留在处理器里
        /// （外观这边判可用性时只能问<strong>已注册的那个</strong>处理器，独立实例会问错对象）。
        /// </remarks>
        internal static (string Raw, string Source) CapturePreference()
        {
            var detected = DetectPreference();
            LastLanguageSource = detected.Source;
            return detected;
        }

        /// <summary>
        /// 检测链本身：命令行 → 编辑器设置 → 本地存档 → 渠道烘焙 → 系统语言。
        /// </summary>
        private static (string Raw, string Source) DetectPreference()
        {
            // 获取启动命令中的设置
            var commandLine = CommandLineUtility.GetForceLanguage();
            if (!string.IsNullOrEmpty(commandLine)) return (commandLine, "CommandLine");

#if UNITY_EDITOR
            // 空串与未选哨兵都不算「选了语言」：否则一个空值会把存档、渠道烘焙、系统语言整条链跳掉
            var editorLanguage = LocalizationSettingsPolicy.EditorLanguage;
            if (!string.IsNullOrEmpty(editorLanguage) && !IsEditorLanguageUnspecified(editorLanguage))
            {
                return (editorLanguage, "EditorSetting");
            }
#endif

            // 用户显式切换过的语言优先于渠道烘焙与系统语言；空值不算写过，整条链照旧往下走
            if (LocalizationSettingsPolicy.TryLoad(out var savedLanguage))
            {
                return (savedLanguage, "SavedSetting");
            }

#if !UNITY_EDITOR
            // 构建期渠道默认语言：先于系统语言生效（玩家改过语言后存档仍优先）
            if (LocalizationSettingsPolicy.TryGetBakedChannelLanguage(out var baked)) return (baked, "ChannelBake");
#endif

            // 否则，使用系统语言；未区分简繁时按简体中文
            var systemLanguage = Application.systemLanguage;
            if (systemLanguage == SystemLanguage.Chinese) systemLanguage = SystemLanguage.ChineseSimplified;
            return (((Language)systemLanguage).Code, "SystemLanguage");
        }

        /// <summary>
        /// 走一遍检测链并把读数交给当前处理器；服务在可能用到处理器语言读数的入口都要先走这一步。
        /// </summary>
        /// <remarks>
        /// 处理器不再自行询问检测链：没交接过就把 <c>CurrentLanguage</c> 报成未选，首启因此兜到语言表首项而不是用户要的语言——
        /// 交接点漏一处不会编译报错，只会表现为「语言选错且没人报错」。来路在没有注册处理器时同样要记：诊断问的是检测链读到了什么。
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void HandPreferenceToHandler() => HandPreferenceTo(Internal_PeekHandler());

        /// <summary>
        /// 把检测链读数交给指定处理器实例；交接给谁与「当前注册的是谁」是两件事，懒加载途中要交给刚拿到的那份。
        /// </summary>
        private static void HandPreferenceTo(ILocalizationService handler)
        {
            var (raw, source) = CapturePreference();
            // 来路在没有注册处理器时同样要记：诊断问的是「检测链这次读到了什么」，不是「谁在用」
            if (handler is LocalizationBackend engine) engine.ApplyPreference(raw, source);
        }

        /// <summary>
        /// 编辑器侧改了「编辑器语言」后代当前处理器交接一次；设置类不该自己碰注册的处理器。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void ApplyEditorLanguagePreference() => HandPreferenceToHandler();

        /// <summary>
        /// 更改当前语言。
        /// </summary>
        /// <param name="language">例如：<see cref="Language.ChineseSimplified"/>。</param>
        /// <param name="logSource">是否打印设置来源。</param>
        public static void ChangeLanguage(Language language, bool logSource = false)
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            HandPreferenceToHandler();
            handler.ChangeLanguage(language, logSource);
            PersistAcceptedLanguage(handler);
        }

        /// <summary>
        /// 更改当前语言。
        /// </summary>
        /// <param name="language">要切换的语言Name或Code。</param>
        public static void ChangeLanguage(string language)
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            HandPreferenceToHandler();
            handler.ChangeLanguage(language);
            PersistAcceptedLanguage(handler);
        }

        /// <summary>
        /// 更改当前语言。
        /// </summary>
        /// <param name="index">要切换已加载的语言索引。</param>
        public static void ChangeLanguage(int index)
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            HandPreferenceToHandler();
            handler.ChangeLanguage(index);
            PersistAcceptedLanguage(handler);
        }

        /// <summary>
        /// 激活上一个语言。
        /// </summary>
        /// <returns>激活的语言名称（未就绪时为 null）。</returns>
        public static string ActivatePreviousLanguage()
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return null;

            HandPreferenceToHandler();
            var name = handler.ActivatePreviousLanguage();
            PersistAcceptedLanguage(handler);
            return name;
        }

        /// <summary>
        /// 激活下一个语言。
        /// </summary>
        /// <returns>激活的语言名称（未就绪时为 null）。</returns>
        public static string ActivateNextLanguage()
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return null;

            HandPreferenceToHandler();
            var name = handler.ActivateNextLanguage();
            PersistAcceptedLanguage(handler);
            return name;
        }

        /// <summary>
        /// 把本轮显式切换受理到的语言记进配置项；没受理（语言没发行、重复选当前语言、切换在进行中）时不动配置项。
        /// </summary>
        /// <remarks>
        /// 只写键、不落盘：是否 flush 由设置界面在用户确认时统一决定，预览过又放弃的切换因此不会写进档。 <br />
        /// 持久化政策的写入点只有服务这一处：直接调处理器的代码换语言但不改配置项，
        /// 首启检测链给的语言也没有写入路径，不会被固化成用户选择。
        /// </remarks>
        private static void PersistAcceptedLanguage(ILocalizationService handler)
        {
            var accepted = (handler as LocalizationBackend)?.LastAcceptedLanguage;
            if (accepted != null) LocalizationSettingsPolicy.Save(accepted.Code);
        }

        /// <summary>
        /// 强制重载本地化词条（配置表热更、远程词库下发后调用；未就绪时为 no-op）。
        /// </summary>
        /// <remarks>
        /// 重载失败（数据源未就绪或整批拒载）保留上一份可用快照。 <br />
        /// 成功换批后自动重注入全部本地化器并广播语言变更；语言未变也会广播，词条内容可能已更新。覆盖层不被换批清空。
        /// </remarks>
        public static void ReloadTexts()
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return;

            HandPreferenceToHandler();
            handler.ReloadTexts();
        }

        /// <summary>
        /// 异步预加载本地化数据（启动期推荐调用，避免首查询承担整表展开的帧尖峰）。
        /// </summary>
        /// <remarks>
        /// 幂等且在途去重：并发调用共享同一任务；已加载或处理器未就绪时立即完成。 <br />
        /// 加载在途期间同步查询按未就绪降级（返回 ID 原文），完成后自动重注入全部本地化器。
        /// </remarks>
        public static UniTask PreloadAsync()
        {
            var handler = Internal_PeekHandler();
            if (handler == null) return UniTask.CompletedTask;

            HandPreferenceToHandler();
            return handler.LoadAsync();
        }

        #endregion

        #region 文本查询 [TEXT QUERIES]

        /// <summary>
        /// 检查当前数据库是否有指定的文本 ID（未就绪时为 false）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Has(string id) => Internal_PeekHandler()?.Has(id) ?? false;

        /// <summary>
        /// 单趟按 ID 取当前语言译文，缺译按处理器口径追踪一次，不返回 ID 原文。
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
        public static string GetTextFromId(string id) =>
            Internal_PeekHandler()?.GetTextFromId(id) ?? id;

        /// <summary>
        /// 根据文本 ID 获取本地化字符串（未就绪时返回 id 原文——保证 UI 可见键名而非空白）。
        /// </summary>
        /// <param name="id">文本 ID。</param>
        /// <param name="p">Format。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetTextFromId(string id, params object[] p) =>
            Internal_PeekHandler()?.GetTextFromId(id, p) ?? id;

        /// <summary>
        /// 根据文本 ID 获取带一个格式化参数的本地化字符串（不装箱路径，见处理器同名重载的说明）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetTextFromId<T1>(string id, T1 arg1) =>
            Internal_PeekHandler()?.GetTextFromId(id, arg1) ?? id;

        /// <summary>
        /// 根据文本 ID 获取带两个格式化参数的本地化字符串（不装箱路径，见 <see cref="GetTextFromId{T1}(string,T1)"/>）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetTextFromId<T1, T2>(string id, T1 arg1, T2 arg2) =>
            Internal_PeekHandler()?.GetTextFromId(id, arg1, arg2) ?? id;

        /// <summary>
        /// 根据文本 ID 获取带三个格式化参数的本地化字符串（不装箱路径，见 <see cref="GetTextFromId{T1}(string,T1)"/>）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetTextFromId<T1, T2, T3>(string id, T1 arg1, T2 arg2, T3 arg3) =>
            Internal_PeekHandler()?.GetTextFromId(id, arg1, arg2, arg3) ?? id;

        /// <summary>
        /// 根据文本 ID 获取带四个格式化参数的本地化字符串（不装箱路径，见 <see cref="GetTextFromId{T1}(string,T1)"/>）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetTextFromId<T1, T2, T3, T4>(string id, T1 arg1, T2 arg2, T3 arg3, T4 arg4) =>
            Internal_PeekHandler()?.GetTextFromId(id, arg1, arg2, arg3, arg4) ?? id;

        /// <summary>
        /// 根据文本 ID 和指定语言获取本地化字符串（无格式化参数路径：不经 params 数组，零分配）。
        /// </summary>
        /// <param name="id">文本 ID。</param>
        /// <param name="language">要获取的语言。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetTextFromIdLanguage(string id, Language language) =>
            Internal_PeekHandler()?.GetTextFromIdLanguage(id, language) ?? id;

        /// <summary>
        /// 根据文本 ID 和指定语言获取本地化字符串（未就绪时返回 id 原文）。
        /// </summary>
        /// <param name="id">文本 ID。</param>
        /// <param name="language">要获取的语言。</param>
        /// <param name="p">Format。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetTextFromIdLanguage(string id, Language language, params object[] p) =>
            Internal_PeekHandler()?.GetTextFromIdLanguage(id, language, p) ?? id;

        /// <summary>
        /// 获取包含指定 ID 的所有语言的字符串字典（未就绪时为 null）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Dictionary<string, string> GetDictionaryFromId(string id) =>
            Internal_PeekHandler()?.GetDictionaryFromId(id);

        /// <summary>
        /// 获取所有多语言索引（未就绪时为 null）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static List<string> GetAllIds() => Internal_PeekHandler()?.GetAllIds();

        /// <summary>
        /// 取复数词条（未就绪时返回 ID 原文）：按当前语言的 CLDR 规则选中 <c>id#类别</c>，回落 <c>id#other</c> 与裸 key。
        /// </summary>
        /// <remarks>占位符约定：<c>{0}</c> = 数量，<c>{1..}</c> = 调用方参数；格式化文化跟随当前语言。</remarks>
        /// <param name="id">复数词条基础 ID。</param>
        /// <param name="count">数量（决定 CLDR 类别，同时作为 <c>{0}</c>）。</param>
        /// <param name="p">附加格式化参数。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetPluralTextFromId(string id, long count, params object[] p) =>
            Internal_PeekHandler()?.GetPluralTextFromId(id, count, p) ?? id;

        /// <summary>
        /// 取复数词条（单参强类型重载，走 ZString 零装箱快路径）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetPluralTextFromId<T1>(string id, long count, T1 arg1) =>
            Internal_PeekHandler()?.GetPluralTextFromId(id, count, arg1) ?? id;

        /// <summary>
        /// 取复数词条（双参强类型重载，走 ZString 零装箱快路径）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetPluralTextFromId<T1, T2>(string id, long count, T1 arg1, T2 arg2) =>
            Internal_PeekHandler()?.GetPluralTextFromId(id, count, arg1, arg2) ?? id;

        /// <summary>
        /// 取复数词条（三参强类型重载，走 ZString 零装箱快路径）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetPluralTextFromId<T1, T2, T3>(string id, long count, T1 arg1, T2 arg2, T3 arg3) =>
            Internal_PeekHandler()?.GetPluralTextFromId(id, count, arg1, arg2, arg3) ?? id;

        /// <summary>
        /// 取复数词条（四参强类型重载，走 ZString 零装箱快路径）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetPluralTextFromId<T1, T2, T3, T4>(string id, long count, T1 arg1, T2 arg2, T3 arg3, T4 arg4) =>
            Internal_PeekHandler()?.GetPluralTextFromId(id, count, arg1, arg2, arg3, arg4) ?? id;

        #endregion

        #region 本地化器 [LOCALIZERS]

        /// <summary>
        /// 添加本地化器。
        /// </summary>
        /// <remarks>服务未就绪时入挂起队列（去重），<see cref="OnInit"/> 回灌；就绪后直发处理器。</remarks>
        public static void AddLocalizer(LocalizerBase localizer)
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
        public static void RemoveLocalizer(LocalizerBase localizer)
        {
            if (localizer == null) return;
            if (LocalizerBase.UnregisterPendingLocalizer(localizer)) return;

            Internal_PeekHandler()?.RemoveLocalizer(localizer);
        }

        /// <summary>
        /// 回灌挂起队列中的本地化器（<see cref="OnInit"/> 内调用；处理器未就绪时保留队列不丢注册）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void ReplayPendingLocalizers()
        {
            LocalizerBase.DrainPendingLocalizers(Internal_PeekHandler());
        }

        #endregion

        #region 订阅与运行时覆盖 [SUBSCRIPTION & OVERLAY]

        /// <summary>
        /// 以句柄订阅语言变更（与 <see cref="onLanguageChanged"/> 同一次派发，但 Dispose 即摘除、关服自动作废）。
        /// </summary>
        /// <returns>订阅句柄；服务未就绪时返回一个立即可 Dispose 的空句柄。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static IDisposable SubscribeLanguageChanged(Action<Language> callback) =>
            Internal_PeekHandler()?.SubscribeLanguageChanged(callback) ?? LanguageChangeSubscription.Completed;

        /// <summary>
        /// 覆盖指定语言下的一批词条（运营热改文案、QA 强改、远程补丁走同一条路）。
        /// </summary>
        /// <remarks>叠加语义：未覆盖的词条仍取批内译文，空或仅空白值等同于不覆盖；覆盖层不跨服务关闭存活。</remarks>
        /// <param name="sourceId">来源标识（诊断用，同名即同一层）。</param>
        /// <param name="language">被覆盖的语言。</param>
        /// <param name="entries">key → 新译文。</param>
        /// <returns>该层累计覆盖条数；服务未就绪、参数不合法或语言未收录时为 -1。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int SetStringOverlay(string sourceId, Language language, IEnumerable<KeyValuePair<string, string>> entries) =>
            Internal_PeekHandler()?.SetStringOverlay(sourceId, language, entries) ?? -1;

        /// <summary>
        /// 撤掉某个来源的全部覆盖（未就绪时为 false）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ClearStringOverlay(string sourceId) => Internal_PeekHandler()?.ClearStringOverlay(sourceId) ?? false;

        /// <summary>
        /// 撤掉全部覆盖层。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ClearAllStringOverlays() => Internal_PeekHandler()?.ClearAllStringOverlays();

        #endregion

        #region 缺译追踪 [MISSING TRACKING]

        /// <summary>已记录的去重缺译 key 数（未就绪为 0；数据未加载期间的查询不计缺译）。</summary>
        public static int MissingKeyCount => Internal_PeekHandler()?.MissingKeyCount ?? 0;

        /// <summary>缺译事件总数，含同一 key 的重复命中（未就绪为 0）。</summary>
        public static int MissingKeyEventCount => Internal_PeekHandler()?.MissingKeyEventCount ?? 0;

        /// <summary>
        /// 取已记录缺译 key 的有序快照（未就绪为空数组；不触发数据加载）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string[] GetMissingKeys() => Internal_PeekHandler()?.GetMissingKeys() ?? Array.Empty<string>();

        /// <summary>
        /// 清空缺译记录（QA 巡检回合之间重置；未就绪为 no-op）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ClearMissingKeys() => Internal_PeekHandler()?.ClearMissingKeys();

        #endregion
    }
}
