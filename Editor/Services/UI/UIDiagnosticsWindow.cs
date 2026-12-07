using Moirai.Atropos;
using Moirai.Atropos.UI;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.UI.Editor.Diagnostics
{
    /// <summary>
    /// UI 诊断窗口（编辑器）：运行时只读展示窗口栈/停放/导航/Loading/Toast 与最近事件，操作走正式 API。
    /// </summary>
    /// <remarks>与游戏内调试器共用 <see cref="UIDiagnosticsDrawer"/>；仅在播放模式下取用服务，避免编辑期误装配。</remarks>
    public sealed class UIDiagnosticsWindow : EditorWindow
    {
        /// <summary>滚动位置。</summary>
        private Vector2 _scroll;

        /// <summary>
        /// 打开 UI 诊断窗口。
        /// </summary>
        [MenuItem("Tools/Moirai/UI/UI 诊断", priority = 100)]
        private static void Open()
        {
            var window = GetWindow<UIDiagnosticsWindow>();
            window.titleContent = new GUIContent("UI 诊断");
            window.Show();
        }

        /// <summary>
        /// 绘制面板：非播放模式提示，播放模式读取快照并保持刷新。
        /// </summary>
        private void OnGUI()
        {
            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("进入播放模式后查看 UI 运行时诊断。", MessageType.Info);
                return;
            }

            IUIService service;
            try
            {
                service = UIService.Internal_PeekHandler();
            }
            catch (System.Exception exception)
            {
                EditorGUILayout.HelpBox($"UI 服务装配失败：{exception.Message}", MessageType.Error);
                return;
            }

            if (service == null)
            {
                EditorGUILayout.HelpBox("UI 服务尚未装配。", MessageType.Warning);
                return;
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            UIDiagnosticsDrawer.Draw(service.CaptureSnapshot(), service);
            EditorGUILayout.EndScrollView();
            Repaint();
        }
    }
}
