using System;
using UnityEngine;
using UObject = UnityEngine.Object;
using static Moirai.Atropos.LogSink;

namespace Moirai.Atropos
{
    /// <summary>
    /// 游戏框架日志外观：统一的静态日志入口，后端由 <see cref="Handler"/> 替换。
    /// </summary>
    /// <remarks>
    /// 等级过滤在各 <see cref="LogSink"/> 的 <see cref="LogSink.Log"/> 入口按 <see cref="LogSink.MinimumLevel"/> <br />
    /// 执行（含全局拦截器转发的三方日志）；
    /// <see cref="onMessageLogged"/> 仅在日志通过过滤后触发。
    /// 未显式设置处理器且 GameAppSettings 未配置时回退默认后端（DefaultLogSink）；切换后端在 GameAppSettings 配置。 <br />
    /// 日志方法由 T4 模板生成，见 <c>LogUtility.LogMethods.tt</c>。
    /// </remarks>
    [ProviderHandlerHost(typeof(LogSink), typeof(DefaultLogSink))]
    public static partial class LogUtility
    {
        #region 处理器 [HANDLER]

        private static LogSink GetHandlerFromSettings() => GameAppSettings.LogSink;

        /// <summary>
        /// 判定指定日志等级当前是否会被实际记录（含 <see cref="onMessageLogged"/> 事件）。
        /// </summary>
        /// <remarks>
        /// T4 生成的日志入口以它做前置短路——被 <see cref="LogSink.MinimumLevel"/> 过滤的调用在字符串构造前即返回， <br />
        /// 消除"日志已过滤、参数仍格式化"的分配；判定与 <see cref="RaiseMessageLogged"/> 同源，不改变事件契约。 <br />
        /// 业务侧亦可用它守护昂贵参数求值或高频调试输出。
        /// </remarks>
        /// <param name="logLevel">日志等级。</param>
        /// <returns>等级未被过滤时返回 <see langword="true"/>。</returns>
        internal static bool IsEnabled(ELogLevel logLevel)
        {
            return Handler.MinimumLevel <= logLevel;
        }

        #endregion

        #region 事件回调 [EVENTS]

        /// <summary>日志事件回调，每次日志经 <see cref="LogSink.Log"/> 记录后触发。</summary>
        /// <remarks>
        /// 仅在日志通过 <see cref="LogSink.MinimumLevel"/> 过滤后触发，被过滤的日志不触发。 <br />
        /// 可用于调试器内嵌控制台、测试断言等场景。
        /// </remarks>
        internal static event Action<ELogLevel, string, Exception> onMessageLogged;

        /// <summary>公开遥测接缝：Fatal 级日志（灾难性故障）通过过滤后触发，供宿主接崩溃/异常上报（Sentry、Bugly 一类）。</summary>
        /// <remarks>
        /// 触发点与 <see cref="onMessageLogged"/> 同源同判定：由 <see cref="RaiseMessageLogged"/> 在 Fatal 级触发一次—— <br />
        /// 事件本身只承载 Fatal 一级，故载荷不带级别枚举（级别枚举嵌在 <see cref="LogSink"/> 内、不对非派生方开放，
        /// 公共事件签名引用它会报 CS7025）。message 为已格式化的日志正文、exception 为关联异常（可能为 null）。 <br />
        /// 订阅方异常由框架就地记录并隔离——上报通道故障不得打断日志管线与游戏线程； <br />
        /// 订阅方须自行保证线程安全：日志可能来自非主线程（如 <c>Application.logMessageReceivedThreaded</c> 转发链）。 <br />
        /// 生产排查建议配套 <see cref="LogSink.MinimumLevel"/> ≥ Info（发布构建默认已抬到 Info）。
        /// </remarks>
        public static event Action<string, Exception> onFatalLogged;

        /// <summary>公开日志正文接缝：任意等级日志通过过滤后触发，供宿主与附属包捕获已格式化正文（内嵌控制台、测试断言等）。</summary>
        /// <remarks>
        /// 与内部 <see cref="onMessageLogged"/> 同源同判定，但不暴露 <c>LogSink.ELogLevel</c> 内部等级枚举，
        /// 附属包无需友元程序集即可订阅。订阅方异常由框架就地记录并隔离（坏监听器不得打断日志管线）； <br />
        /// 订阅方须自行保证线程安全：日志可能来自非主线程（如 <c>Application.logMessageReceivedThreaded</c> 转发链）。
        /// </remarks>
        public static event Action<string, Exception> onAnyMessageLogged;

        /// <summary>
        /// 触发日志事件回调。由 T4 生成的方法在记录日志后调用。
        /// </summary>
        /// <param name="logLevel">日志等级。</param>
        /// <param name="message">已格式化的日志内容。</param>
        /// <param name="exception">关联异常，无异常时为 null。</param>
        internal static void RaiseMessageLogged(ELogLevel logLevel, string message, Exception exception)
        {
            // 事件契约：与各 Handler 内部过滤同判定——低于 MinimumLevel 的日志不触发事件
            if (Handler.MinimumLevel > logLevel) return;

            onMessageLogged?.Invoke(logLevel, message, exception);

            // 公开正文接缝：订阅方异常就地隔离（外部监听器坏了不该让日志管线中断）
            if (onAnyMessageLogged != null)
            {
                try
                {
                    onAnyMessageLogged(message, exception);
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.unityLogger.LogException(ex);
                }
            }

            // Fatal 额外走公开遥测面；订阅方异常就地隔离（上报通道坏了不该让游戏跟着坏）。
            // 直写 UnityEngine.Debug（不能走 LogUtility.Fatal——遥测面坏循环重入），
            // 全限定防本类 Debug 方法遮蔽（CS0119）。
            if (logLevel == ELogLevel.Fatal && onFatalLogged != null)
            {
                try
                {
                    onFatalLogged(message, exception);
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.unityLogger.LogException(ex);
                }
            }
        }

        #endregion

        #region 异常重载 [EXCEPTION OVERLOADS]

        /// <summary>
        /// 断言严重错误级别日志。
        /// </summary>
        /// <param name="condition">条件。</param>
        [HideInCallstack]
        public static void Assert(bool condition)
        {
            if (!condition)
            {
                Fatal("{0}\n{1}", "Assert Failed", System.Environment.StackTrace);
            }
        }

        /// <summary>
        /// 断言严重错误级别日志。
        /// </summary>
        /// <param name="condition">条件。</param>
        /// <param name="retStr">断言输出字符串。</param>
        [HideInCallstack]
        public static void Assert(bool condition, string retStr)
        {
            if (!condition)
            {
                Fatal("{0}\n{1}", "Assert Failed" + retStr, System.Environment.StackTrace);
            }
        }

        /// <summary>
        /// 打印错误级别日志，输出异常信息与堆栈。
        /// </summary>
        /// <param name="exception">日志异常。</param>
        /// <param name="context">日志关联对象（Console 点击可定位）。</param>
        [HideInCallstack]
        public static void Error(Exception exception, UObject context = null)
        {
            if (!IsEnabled(ELogLevel.Error)) return;
            var msg = exception?.ToString() ?? string.Empty;
            Handler.Log(ELogLevel.Error, msg, exception, context);
            RaiseMessageLogged(ELogLevel.Error, msg, exception);
        }

        /// <summary>
        /// 打印严重错误级别日志，输出异常信息与堆栈。
        /// </summary>
        /// <param name="exception">日志异常。</param>
        /// <param name="context">日志关联对象（Console 点击可定位）。</param>
        [HideInCallstack]
        public static void Fatal(Exception exception, UObject context = null)
        {
            if (!IsEnabled(ELogLevel.Fatal)) return;
            var msg = exception?.ToString() ?? string.Empty;
            Handler.Log(ELogLevel.Fatal, msg, exception, context);
            RaiseMessageLogged(ELogLevel.Fatal, msg, exception);
        }

        #endregion

        #region 重置 [RESET]

        /// <summary>
        /// 重置所有静态状态（事件回调）。主要用于测试隔离。
        /// </summary>
        public static void ResetStatics()
        {
            DisableGlobalInterception();
            onMessageLogged = null;
            onAnyMessageLogged = null;
            onFatalLogged = null;
        }

        #endregion

        #region 全局拦截 [GLOBAL INTERCEPTION]

        private static ILogHandler s_OriginalUnityHandler;
        private static UnityLogInterceptor s_Interceptor;

        /// <summary>当前全局拦截是否已启用。</summary>
        public static bool IsGlobalInterceptionEnabled => s_Interceptor != null;

        /// <summary>
        /// 启用全局日志拦截：替换 <c>UnityEngine.Debug.unityLogger.logHandler</c>，使所有 Unity 日志（含第三方插件）经过框架日志管线。
        /// </summary>
        /// <remarks>启用后第三方插件的 <c>Debug.Log</c> 转发到当前 <see cref="Handler"/>；重复调用幂等。</remarks>
        [HideInCallstack]
        public static void EnableGlobalInterception()
        {
            if (s_Interceptor != null) return;

            var current = UnityEngine.Debug.unityLogger.logHandler;
            if (current is UnityLogInterceptor) return;

            s_OriginalUnityHandler = current;
            s_Interceptor = new UnityLogInterceptor(s_OriginalUnityHandler);
            UnityEngine.Debug.unityLogger.logHandler = s_Interceptor;
        }

        /// <summary>
        /// 禁用全局日志拦截，恢复原始 Unity logHandler。
        /// </summary>
        [HideInCallstack]
        public static void DisableGlobalInterception()
        {
            if (s_Interceptor == null) return;

            UnityEngine.Debug.unityLogger.logHandler = s_OriginalUnityHandler;
            s_Interceptor = null;
            s_OriginalUnityHandler = null;
        }

        /// <summary>
        /// 获取可直写 Unity 控制台、绕过全局拦截器的 logHandler。
        /// </summary>
        /// <remarks>
        /// 各 <see cref="LogSink"/> 的后端输出必须经由本方法获取通道： 直接使用 <c>Debug.unityLogger</c> 会被 <see cref="UnityLogInterceptor"/> <br />
        /// 当作第三方日志重捕，造成级别前缀叠加。 <br />
        /// 与初始化顺序无关：拦截未启用时返回当前 handler，启用后返回拦截器锁定的原始 handler。
        /// </remarks>
        internal static ILogHandler GetBypassUnityHandler()
        {
            // 先读入局部再判空：若 DisableGlobalInterception（如测试的 ResetStatics）在判空与取
            // OriginalHandler 之间把 s_Interceptor 置空，直接链式访问会 NRE。
            var interceptor = s_Interceptor;
            return interceptor != null ? interceptor.OriginalHandler : UnityEngine.Debug.unityLogger.logHandler;
        }

        #endregion
    }
}
