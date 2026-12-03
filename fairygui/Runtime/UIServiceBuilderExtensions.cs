using Moirai.Atropos.UI.Runtime;

namespace Moirai.Atropos.UI.FairyGUI
{
    /// <summary>
    /// FairyGUI 后端构建器扩展：把 FairyGUI 后端登记进 UI 服务构建器。
    /// </summary>
    /// <remarks>
    /// 配置资产可直接以 <see cref="FairyGUIBackendFactory"/> 对应的 <see cref="FairyGUIBackendHandler"/> 启用本后端；
    /// 本扩展仅作为隔离测试/代码装配时的快捷入口，不依赖后端目录登记。
    /// </remarks>
    public static class UIServiceBuilderExtensions
    {
        /// <summary>把 FairyGUI 后端工厂加入构建器（宿主实现前开窗走 BackendUnavailable 门禁）。</summary>
        /// <param name="builder">UI 服务构建器。</param>
        /// <returns>构建器本身。</returns>
        public static UIServiceBuilder WithFairyGUI(this UIServiceBuilder builder)
        {
            return builder.WithBackend(new FairyGUIBackendFactory());
        }
    }
}
