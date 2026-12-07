using Moirai.Atropos.Debugger;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// UI 服务调试窗口：只读展示窗口/导航/Loading/Toast 快照与最近事件，操作走正式 API（§12.3）。
    /// </summary>
    public sealed class UIDebuggerWindow : ServiceDebugView
    {
        /// <summary>获取所属服务。</summary>
        private readonly UIService _service;

        /// <summary>构造调试窗口。</summary>
        /// <param name="service">所属服务。</param>
        public UIDebuggerWindow(UIService service)
        {
            _service = service;
        }

        /// <inheritdoc />
        public override string Title => "UI";

        /// <inheritdoc />
        public override bool IsReady => _service != null;

        /// <inheritdoc />
        protected override void OnDrawContent()
        {
            UIDiagnosticsDrawer.Draw(_service.CaptureSnapshot(), _service);
        }
    }
}
