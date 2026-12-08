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
        /// 构造 UGUI 后端描述符：全量能力，默认场景优先（<see cref="EUIHostMode.Auto"/>）。
        /// </summary>
        public UGUIBackendDescriptor()
            : this(EUIHostMode.Auto)
        {
        }

        /// <summary>
        /// 构造 UGUI 后端描述符，并指定宿主接入模式。
        /// </summary>
        /// <param name="hostMode">
        /// 宿主接入模式：<see cref="EUIHostMode.Auto"/> 按 <c>UIRootBinding</c> 三档解析取 UI 根并认领其下画布，
        /// 根下无画布时在根之下自建；<see cref="EUIHostMode.OwnRoot"/> 自带相机与画布且不碰 UI 根；
        /// <see cref="EUIHostMode.SharedRoot"/> 挂到合成根；<see cref="EUIHostMode.Overlay"/> 只叠渲染。
        /// </param>
        public UGUIBackendDescriptor(EUIHostMode hostMode)
            : base(BACKEND_ID, "UGUI",
                EUIBackendCapability.Window | EUIBackendCapability.Text | EUIBackendCapability.Image
                | EUIBackendCapability.Button | EUIBackendCapability.Input | EUIBackendCapability.List
                | EUIBackendCapability.DragDrop | EUIBackendCapability.Tooltip
                | EUIBackendCapability.KeyboardNavigation | EUIBackendCapability.GamepadNavigation
                | EUIBackendCapability.SafeArea | EUIBackendCapability.Transition | EUIBackendCapability.Pooling
                | EUIBackendCapability.Diagnostics | EUIBackendCapability.Widget,
                0, 0, hostMode)
        {
        }
    }
}
