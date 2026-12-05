namespace Moirai.Atropos.Debugger
{
    /// <summary>
    /// 调试器设置取数口：门面不直接引用设置类型。
    /// </summary>
    internal static class DebuggerSettingsPolicy
    {
        /// <summary>调试器激活策略（不依赖服务注册状态）。</summary>
        internal static DebuggerActiveWindowType ActiveWindowType => DebuggerServiceSettings.ActiveWindowType;
    }
}
