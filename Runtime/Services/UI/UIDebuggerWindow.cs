using Moirai.Atropos.Debugger;
using Moirai.Atropos.UI.Contracts;
using UnityEngine;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// UI 服务调试窗口：只读展示服务诊断与窗口栈快照，不进入更新热路径。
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
            var diagnostics = _service.Diagnostics;
            GUILayout.Label($"Open/Close: {diagnostics.OpenWindowCount} / {diagnostics.CloseWindowCount}");
            GUILayout.Label($"OpenFailed/HookFailed: {diagnostics.OpenFailureCount} / {diagnostics.HookFailureCount}");
            GUILayout.Label($"Modal: {_service.CurrentModal?.WindowId ?? "(none)"}");
            GUILayout.Label($"Top: {_service.GetTopWindow()?.WindowId ?? "(none)"}");
            GUILayout.Label($"Focus: {_service.FocusCoordinator.CurrentFocus?.OwnerHandle.Id.ToString() ?? "(none)"}");
        }
    }
}
