using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using UnityEngine;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// UI 诊断绘制：游戏内调试窗口与编辑器窗口共用的 IMGUI 渲染（只读快照 + 正式 API 操作）。
    /// </summary>
    /// <remarks>仅在调试面板打开期间绘制，不进更新热路径；操作一律经 <see cref="IUIService"/>。</remarks>
    public static class UIDiagnosticsDrawer
    {
        /// <summary>可见事件上限（避免面板无限长）。</summary>
        public const int MAX_VISIBLE_EVENTS = 12;

        /// <summary>
        /// 绘制诊断快照与操作按钮。
        /// </summary>
        /// <param name="snapshot">快照。</param>
        /// <param name="service">目标服务（操作走正式 API）。</param>
        public static void Draw(UISnapshot snapshot, IUIService service)
        {
            if (snapshot == null || service == null)
            {
                return;
            }

            DrawOverview(snapshot);
            DrawWindows(snapshot, service);
            DrawActions(service);
            DrawEvents(snapshot);
        }

        /// <summary>
        /// 绘制计数、栈顶/模态/焦点、导航与 Loading/Toast 概览。
        /// </summary>
        /// <param name="snapshot">快照。</param>
        private static void DrawOverview(UISnapshot snapshot)
        {
            var diagnostics = snapshot.Diagnostics;
            GUILayout.Label($"Open/Close: {diagnostics.OpenWindowCount} / {diagnostics.CloseWindowCount}");
            GUILayout.Label(
                $"OpenFailed/HookFailed/Timeout: {diagnostics.OpenFailureCount} / {diagnostics.HookFailureCount} / {diagnostics.TransitionTimeoutCount}");
            var error = diagnostics.LastErrorCode == EUIErrorCode.None
                ? "(none)"
                : $"{diagnostics.LastErrorCode} @ {diagnostics.LastErrorWindowId}";
            GUILayout.Label($"LastError: {error}");
            GUILayout.Label($"Modal: {snapshot.ModalWindowId ?? "(none)"}");
            GUILayout.Label($"Top: {snapshot.TopWindowId ?? "(none)"}");
            GUILayout.Label($"Focus: {(snapshot.FocusWindowId == 0 ? "(none)" : snapshot.FocusWindowId.ToString())}");
            GUILayout.Label(
                $"Navigation: depth={snapshot.NavigationDepth} page={snapshot.CurrentPageId ?? "(none)"}");
            GUILayout.Label($"Loading: active={snapshot.LoadingActiveCount} showing={snapshot.LoadingShowing}");
            GUILayout.Label($"Toast: active={snapshot.ToastActiveCount}");
        }

        /// <summary>
        /// 绘制窗口列表（栈顶在前），每行提供关闭按钮。
        /// </summary>
        /// <param name="snapshot">快照。</param>
        /// <param name="service">目标服务。</param>
        private static void DrawWindows(UISnapshot snapshot, IUIService service)
        {
            GUILayout.Space(4f);
            GUILayout.Label($"Windows: {snapshot.Windows.Length}");
            for (var i = snapshot.Windows.Length - 1; i >= 0; i--)
            {
                var window = snapshot.Windows[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(Describe(window), GUILayout.ExpandWidth(true));
                if (GUILayout.Button("Close", GUILayout.Width(56f)))
                {
                    service.Close(window.WindowId);
                }

                GUILayout.EndHorizontal();
            }
        }

        /// <summary>
        /// 绘制全局操作按钮（关闭全部、清停放缓存、系统返回）。
        /// </summary>
        /// <param name="service">目标服务。</param>
        private static void DrawActions(IUIService service)
        {
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Close All"))
            {
                service.CloseAll();
            }

            if (GUILayout.Button("Trim Cache"))
            {
                service.TrimCache();
            }

            if (GUILayout.Button("System Back"))
            {
                service.HandleSystemBack();
            }

            GUILayout.EndHorizontal();
        }

        /// <summary>
        /// 绘制最近事件（新事件在前）。
        /// </summary>
        /// <param name="snapshot">快照。</param>
        private static void DrawEvents(UISnapshot snapshot)
        {
            if (snapshot.Events.Length == 0)
            {
                return;
            }

            GUILayout.Space(4f);
            GUILayout.Label($"Events (latest {Mathf.Min(snapshot.Events.Length, MAX_VISIBLE_EVENTS)} of {snapshot.Events.Length})");
            var count = Mathf.Min(snapshot.Events.Length, MAX_VISIBLE_EVENTS);
            for (var i = 0; i < count; i++)
            {
                var ev = snapshot.Events[i];
                var error = ev.ErrorCode == EUIErrorCode.None ? string.Empty : $" {ev.ErrorCode}";
                GUILayout.Label($"#{ev.Sequence} {ev.Kind} {ev.WindowId ?? "(none)"}{error}");
            }
        }

        /// <summary>
        /// 拼一行窗口描述：层级/身份/状态/深度与停放、页面、模态、绑定标记。
        /// </summary>
        /// <param name="window">窗口快照。</param>
        /// <returns>描述文本。</returns>
        private static string Describe(UIWindowSnapshot window)
        {
            var flags = string.Empty;
            if (window.IsParked)
            {
                var remaining = window.CacheRemainingSeconds < 0f
                    ? "inf"
                    : window.CacheRemainingSeconds.ToString("0.0") + "s";
                flags += $" parked({remaining})";
            }

            if (window.InNavigation)
            {
                flags += " page";
            }

            if (window.IsModal)
            {
                flags += " modal";
            }

            if (window.HasBindingScope)
            {
                flags += " bound";
            }

            if (window.IsPersistent)
            {
                flags += " persistent";
            }

            var visible = window.Visible ? "vis" : "hid";
            var interactable = window.Interactable ? "on" : "off";
            return $"[{window.Layer}] {window.WindowId}#{window.HandleId}:{window.Generation} {window.State}" +
                   $" depth={window.Depth} {visible}/{interactable}{flags}";
        }
    }
}
