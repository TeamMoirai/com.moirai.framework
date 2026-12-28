namespace Moirai.Atropos.Debugger
{
    /// <summary>
    /// 服务调试面板能力接口（可选）：服务后端实现后，调试器会在服务就绪时自动登记 / 注销其面板。
    /// </summary>
    /// <remarks>
    /// 服务后端不必声明 <see cref="IDebuggerService"/> 依赖：调试器后端初始化时扫描已注册服务， <br />
    /// 对实现本接口的实例调用 <see cref="RegisterDebuggerPanels"/>，运行期注册 / 注销 / 关停由生命周期拦截器跟进。 <br />
    /// 插件后端可实现本接口以提供调试面板；未实现的服务不产生面板，也不影响正常启停。
    /// </remarks>
    public interface IServiceDebuggerPanels
    {
        /// <summary>
        /// 向调试器登记本服务的调试面板。
        /// </summary>
        /// <param name="debugger">调试器服务契约实例（经其登记窗口）。</param>
        void RegisterDebuggerPanels(IDebuggerService debugger);

        /// <summary>
        /// 从调试器注销本服务的调试面板。
        /// </summary>
        /// <param name="debugger">调试器服务契约实例（经其注销窗口）。</param>
        void UnregisterDebuggerPanels(IDebuggerService debugger);
    }
}
