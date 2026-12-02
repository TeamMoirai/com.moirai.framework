using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.UGUI
{
    /// <summary>
    /// UGUI 后端描述符：标识 ugui，声明 UGUI 全量能力矩阵。
    /// </summary>
    public sealed class UGUIBackendDescriptor : UIBackendDescriptor
    {
        /// <summary>UGUI 后端标识。</summary>
        public const string BACKEND_ID = "ugui";

        /// <summary>
        /// 构造 UGUI 后端描述符：全量能力，默认优先级。
        /// </summary>
        public UGUIBackendDescriptor()
            : this(EUIHostMode.OwnRoot)
        {
        }

        /// <summary>
        /// 构造 UGUI 后端描述符，并指定宿主接入模式。
        /// </summary>
        /// <param name="hostMode">
        /// 宿主接入模式：<see cref="EUIHostMode.OwnRoot"/> 自带相机与 Canvas 根（单后端默认）；
        /// <see cref="EUIHostMode.SharedRoot"/> 不建相机、挂到合成根；<see cref="EUIHostMode.Overlay"/> 只叠渲染。
        /// </param>
        public UGUIBackendDescriptor(EUIHostMode hostMode)
            : base(BACKEND_ID, "UGUI",
                EUIBackendCapability.Window | EUIBackendCapability.Text | EUIBackendCapability.Image
                | EUIBackendCapability.Button | EUIBackendCapability.Input | EUIBackendCapability.List
                | EUIBackendCapability.DragDrop | EUIBackendCapability.Tooltip
                | EUIBackendCapability.KeyboardNavigation | EUIBackendCapability.GamepadNavigation
                | EUIBackendCapability.SafeArea | EUIBackendCapability.Transition | EUIBackendCapability.Pooling
                | EUIBackendCapability.Diagnostics,
                0, 0, hostMode)
        {
        }
    }
}
