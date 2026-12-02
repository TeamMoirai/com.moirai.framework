using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.FairyGUI
{
    /// <summary>
    /// FairyGUI 后端工厂。
    /// </summary>
    public sealed class FairyGUIBackendFactory : IUIBackendFactory
    {
        /// <summary>创建 FairyGUI 后端实例（生产探测）。</summary>
        /// <returns>新的 FairyGUI 后端。</returns>
        public IUIBackend Create()
        {
            return new FairyGUIBackend(new FairyGUIBackendDescriptor(), new FairyGUIAssemblyProbe());
        }
    }
}
