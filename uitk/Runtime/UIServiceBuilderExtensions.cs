using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>
    /// UITK 后端构建器扩展：把 UITK 后端登记进 UI 服务构建器。
    /// </summary>
    /// <remarks>
    /// 登记即幂等写入公开目录（<see cref="UIBackendCatalog"/>），对齐 <c>WithUGUI()</c> 的装配模式：
    /// 两条启用路径等价——扩展方法 <c>WithUITK()</c>，或设置资产启用清单列 <c>CatalogBackendHandler("uitk")</c>。
    /// </remarks>
    public static class UIServiceBuilderExtensions
    {
        /// <summary>登记内置 UITK 后端，并幂等写入公开登记目录。</summary>
        /// <param name="builder">UI 服务构建器。</param>
        /// <returns>构建器本身。</returns>
        public static UIServiceBuilder WithUITK(this UIServiceBuilder builder)
        {
            if (!UIBackendCatalog.TryGet(UITKBackendDescriptor.BACKEND_ID, out _, out _))
            {
                UIBackendCatalog.Register(UITKBackendDescriptor.BACKEND_ID,
                    new UITKBackendDescriptor(), new UITKBackendFactory());
            }

            return builder.WithBackend(new UITKBackendFactory());
        }
    }
}
