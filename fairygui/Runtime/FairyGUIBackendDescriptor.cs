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
        /// <param name="hostMode">
        /// 宿主接入模式，默认 <see cref="EUIHostMode.Auto"/>：Stage 挂到 <c>UIRootBinding</c> 解析出的 UI 根下统一编组，
        /// 缺根时兜底新建；<see cref="EUIHostMode.OwnRoot"/> 保持全局 Stage 不挂根。
        /// </param>
        public FairyGUIBackendDescriptor(EUIHostMode hostMode = EUIHostMode.Auto)
            : base(BACKEND_ID, "FairyGUI",
                EUIBackendCapability.Window | EUIBackendCapability.Text | EUIBackendCapability.Image
                | EUIBackendCapability.Button | EUIBackendCapability.Input | EUIBackendCapability.List,
                0, 0, hostMode)
        {
        }
    }
}
