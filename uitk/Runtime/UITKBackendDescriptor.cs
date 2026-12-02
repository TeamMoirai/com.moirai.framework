using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>
    /// UITK 后端描述符：标识 uitk，声明 UI Toolkit 能力矩阵。
    /// </summary>
    public sealed class UITKBackendDescriptor : UIBackendDescriptor
    {
        /// <summary>UITK 后端标识。</summary>
        public const string BACKEND_ID = "uitk";

        /// <summary>
        /// 构造 UITK 后端描述符：仅声明已实现能力、默认优先级。
        /// </summary>
        public UITKBackendDescriptor()
            : base(BACKEND_ID, "UIToolkit",
                EUIBackendCapability.Window | EUIBackendCapability.Text | EUIBackendCapability.Image
                | EUIBackendCapability.Button | EUIBackendCapability.Input | EUIBackendCapability.List
                | EUIBackendCapability.SafeArea,
                0, 0)
        {
        }
    }
}
