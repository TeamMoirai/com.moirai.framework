using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Tests.EditorMode.Window
{
    /// <summary>
    /// 窗口栈/租约/协调器测试共用的探针窗口夹具。
    /// </summary>
    internal class ProbeWindow : Moirai.Atropos.UI.Contracts.UIWindow
    {
        /// <summary>全局探针窗口编号。</summary>
        private static int s_NextId = 1;

        /// <summary>
        /// 构造探针窗口：句柄自动编号，层级与模态档由用例指定。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="isModal">是否模态。</param>
        /// <param name="layer">窗口层级，默认常规 UI 层。</param>
        public ProbeWindow(string windowId, bool isModal, int layer = (int)Moirai.Atropos.UI.Contracts.EUILayer.UI)
        {
            Initialize(new UIWindowHandle(s_NextId++, 1), windowId, layer, windowId, false, false);
            SetModal(isModal);
        }
    }
}
