namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// UI 诊断快照：开窗/关窗/失败计数与活跃窗口数。
    /// </summary>
    /// <remarks>
    /// 发布构建保留计数与错误码；调试字符串与诊断分配不进入更新热路径。
    /// </remarks>
    public sealed class UIDiagnostics
    {
        /// <summary>获取累计成功开窗数。</summary>
        public int OpenWindowCount { get; private set; }

        /// <summary>获取累计关窗数。</summary>
        public int CloseWindowCount { get; private set; }

        /// <summary>获取累计开窗失败数。</summary>
        public int OpenFailureCount { get; private set; }

        /// <summary>获取累计窗口生命周期钩子失败数。</summary>
        public int HookFailureCount { get; private set; }

        /// <summary>获取累计转场超时（超时 Snap）数。</summary>
        public int TransitionTimeoutCount { get; private set; }

        /// <summary>记录一次成功开窗。</summary>
        internal void OnWindowOpened()
        {
            OpenWindowCount++;
        }

        /// <summary>记录一次关窗。</summary>
        internal void OnWindowClosed()
        {
            CloseWindowCount++;
        }

        /// <summary>记录一次开窗失败。</summary>
        internal void OnWindowOpenFailed()
        {
            OpenFailureCount++;
        }

        internal void OnWindowHookFailed()
        {
            HookFailureCount++;
        }

        /// <summary>记录一次转场超时（超时 Snap）。</summary>
        internal void OnTransitionTimeout()
        {
            TransitionTimeoutCount++;
        }
    }
}
