namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入服务注册描述符：仅保留 settings 解析与容器预热所需的装配入口，用户面经 <see cref="GameApp.Input"/> 访问。
    /// </summary>
    [ProviderHandlerHost(typeof(IInputService))]
    internal static partial class InputService
    {
        /// <summary>
        /// 创建默认输入处理器（settings 未配置时的代码兜底，按编译符号选择输入后端）。
        /// </summary>
        /// <returns>默认输入处理器实例；无可用输入后端时返回 <c>null</c>。</returns>
        internal static IInputService CreateDefaultHandler()
        {
#if ENABLE_INPUT_SYSTEM
            return new UnityInputSystemBackend();
#elif ENABLE_LEGACY_INPUT_MANAGER
            return new UnityInputManagerBackend();
#else
            return null;
#endif
        }

        /// <summary>
        /// 从 <see cref="InputServiceSettings"/> 解析输入处理器。
        /// </summary>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static IInputService GetHandlerFromSettings()
        {
            return InputServiceSettings.InputServiceHandler;
        }
    }
}
