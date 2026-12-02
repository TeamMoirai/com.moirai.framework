using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.FairyGUI
{
    /// <summary>
    /// FairyGUI 后端描述符：标识 fairygui；宿主实现前不声明能力。
    /// </summary>
    public sealed class FairyGUIBackendDescriptor : UIBackendDescriptor
    {
        /// <summary>FairyGUI 后端标识。</summary>
        public const string BACKEND_ID = "fairygui";

        /// <summary>
        /// 构造 FairyGUI 后端描述符。
        /// </summary>
        public FairyGUIBackendDescriptor()
            : base(BACKEND_ID, "FairyGUI", EUIBackendCapability.None, 0, 0)
        {
        }
    }
}
