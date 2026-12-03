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
        /// <param name="hostMode">
        /// 宿主接入模式，默认 <see cref="EUIHostMode.Auto"/>：宿主根挂到 <c>UIRootBinding</c> 解析出的 UI 根下统一编组，
        /// 缺根时兜底新建；<see cref="EUIHostMode.OwnRoot"/> 保持独立顶层根，<see cref="EUIHostMode.SharedRoot"/> 只认领不建根。
        /// </param>
        public UITKBackendDescriptor(EUIHostMode hostMode = EUIHostMode.Auto)
            : base(BACKEND_ID, "UIToolkit",
                EUIBackendCapability.Window | EUIBackendCapability.Text | EUIBackendCapability.Image
                | EUIBackendCapability.Button | EUIBackendCapability.Input | EUIBackendCapability.List
                | EUIBackendCapability.SafeArea,
                0, 0, hostMode)
        {
        }
    }
}
