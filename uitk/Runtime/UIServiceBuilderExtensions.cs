using Moirai.Atropos.UI.Runtime;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>
    /// UITK 后端构建器扩展：把 UITK 后端登记进 UI 服务构建器。
    /// </summary>
    /// <remarks>
    /// 配置资产可直接以 <see cref="UITKBackendFactory"/> 对应的 <see cref="UITKBackendHandler"/> 启用本后端；
    /// 本扩展仅作为隔离测试/代码装配时的快捷入口，不依赖后端目录登记。
    /// </remarks>
    public static class UIServiceBuilderExtensions
    {
        /// <summary>把内置 UITK 后端工厂加入构建器。</summary>
        /// <param name="builder">UI 服务构建器。</param>
        /// <returns>构建器本身。</returns>
        public static UIServiceBuilder WithUITK(this UIServiceBuilder builder)
        {
            return builder.WithBackend(new UITKBackendFactory());
        }
    }
}
