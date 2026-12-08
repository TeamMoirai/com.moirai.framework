#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// 编辑器更新泵：编辑态没有 PlayerLoop 可挂，改由 <see cref="EditorApplication.update"/> 推进三阶段。
    /// </summary>
    /// <remarks>
    /// partial 拆分自 <see cref="PlayerLoopDriver"/>——公共 API 零变化（文件级单一职责）。 <br />
    /// 手动驱动下只对时、不推进，切回自动时首帧增量仍是一拍之长。 <br />
    /// 单步增量钳到 <see cref="Time.maximumDeltaTime"/>：编辑器失焦后回焦不把整段空转一次补进帧里。
    /// </remarks>
    internal static partial class PlayerLoopDriver
    {
        #region 状态 [STATE]

        private static bool s_IsEditorPumpRunning;
        private static double s_LastEditorTime;

        #endregion

        /// <summary>编辑器更新泵是否在跑。</summary>
        internal static bool IsEditorPumpRunning => s_IsEditorPumpRunning;

        /// <summary>
        /// 启动编辑器更新泵（幂等）。
        /// </summary>
        private static void StartEditorPump()
        {
            if (s_IsEditorPumpRunning) return;

            s_IsEditorPumpRunning = true;
            s_LastEditorTime = EditorApplication.timeSinceStartup;
            EditorApplication.update += EditorTick;
        }

        /// <summary>
        /// 停止编辑器更新泵（幂等）。
        /// </summary>
        private static void StopEditorPump()
        {
            if (!s_IsEditorPumpRunning) return;

            s_IsEditorPumpRunning = false;
            EditorApplication.update -= EditorTick;
        }

        /// <summary>
        /// 编辑器更新回调：按编辑器时钟取增量推进一帧。
        /// </summary>
        internal static void EditorTick()
        {
            double now = EditorApplication.timeSinceStartup;
            float deltaTime = (float)(now - s_LastEditorTime);
            s_LastEditorTime = now;

            if (s_IsManualDrive) return;

            StepFrame(Mathf.Min(deltaTime, Time.maximumDeltaTime));
        }
    }
}
#endif
