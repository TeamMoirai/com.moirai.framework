using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// 假后端工厂：返回预建实例或按描述符新建。
    /// </summary>
    public sealed class UIFakeBackendFactory : IUIBackendFactory
    {
        /// <summary>预建后端实例；为空时按描述符新建。</summary>
        private readonly UIFakeBackend _backend;

        /// <summary>新建实例用的描述符。</summary>
        private readonly UIFakeBackendDescriptor _descriptor;

        /// <summary>
        /// 构造假后端工厂（预建实例模式）。
        /// </summary>
        /// <param name="backend">预建后端实例。</param>
        public UIFakeBackendFactory(UIFakeBackend backend)
        {
            _backend = backend;
            _descriptor = backend?.Descriptor as UIFakeBackendDescriptor;
        }

        /// <summary>
        /// 构造假后端工厂（描述符模式）。
        /// </summary>
        /// <param name="descriptor">假后端描述符。</param>
        public UIFakeBackendFactory(UIFakeBackendDescriptor descriptor)
        {
            _descriptor = descriptor;
        }

        /// <summary>
        /// 创建假后端实例。
        /// </summary>
        /// <returns>假后端。</returns>
        public IUIBackend Create()
        {
            return _backend ?? new UIFakeBackend(_descriptor);
        }
    }
}
