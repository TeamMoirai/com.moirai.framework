using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.FairyGUI
{
    /// <summary>
    /// FairyGUI 后端描述符：标识 fairygui，声明 GRoot/Stage 宿主已实现的能力矩阵。
    /// </summary>
    public sealed class FairyGUIBackendDescriptor : UIBackendDescriptor
    {
        /// <summary>FairyGUI 后端标识。</summary>
        public const string BACKEND_ID = "fairygui";

        /// <summary>
        /// 构造 FairyGUI 后端描述符。
        /// </summary>
        public FairyGUIBackendDescriptor()
            : base(BACKEND_ID, "FairyGUI",
                EUIBackendCapability.Window | EUIBackendCapability.Text | EUIBackendCapability.Image
                | EUIBackendCapability.Button | EUIBackendCapability.Input | EUIBackendCapability.List,
                0, 0)
        {
        }
    }
}
