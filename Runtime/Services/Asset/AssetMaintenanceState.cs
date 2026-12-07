using System;
using System.Collections.Generic;
using UnityEngine;

namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// 资源卸载与 GC 维护的驱动状态（由 <c>AssetService.TickMaintenance</c> 逐帧推进）。
    /// </summary>
    /// <remarks>门面不持有业务静态字段，状态集中在门面外的域内容器；仅主线程读写。</remarks>
    internal static class AssetMaintenanceState
    {
        internal static bool s_ForceUnloadUnusedAssets;
        internal static bool s_ForceSystemUnloadUnusedAssets;
        internal static bool s_PreorderUnloadUnusedAssets;
        internal static bool s_PerformGCCollect;

        internal static AsyncOperation s_AsyncOperation;
        internal static float s_LastUnloadElapsedSeconds;
        internal static float s_LastGCCollectElapsedSeconds = float.MaxValue;

        // 低内存回调按订阅的 Handler 实例路由：隔离世界互不误转发（引擎全局回调只做扇出）
        private static readonly Dictionary<object, Action> s_LowMemoryHandlers = new Dictionary<object, Action>();

        /// <summary>引擎级低内存事件是否已有唯一扇出入口（避免多 Handler 重复订阅 Application.lowMemory）。</summary>
        internal static bool LowMemorySubscribed;

        /// <summary>
        /// 登记一个 Handler 的低内存回调（同一实例重复登记幂等覆盖）。
        /// </summary>
        /// <param name="handler">订阅的 Handler 实例（作为身份键）。</param>
        /// <param name="callback">低内存回调。</param>
        internal static void RegisterLowMemoryHandler(object handler, Action callback)
        {
            s_LowMemoryHandlers[handler] = callback;
        }

        /// <summary>
        /// 按 Handler 实例退订低内存回调（幂等）。
        /// </summary>
        /// <param name="handler">退订的 Handler 实例。</param>
        /// <returns>退订后已无登记 Handler 返回 <c>true</c>（可摘掉引擎事件）。</returns>
        internal static bool UnregisterLowMemoryHandler(object handler)
        {
            s_LowMemoryHandlers.Remove(handler);
            return s_LowMemoryHandlers.Count == 0;
        }

        /// <summary>
        /// 扇出低内存回调到当前登记的全部 Handler（只读快照，回调内退订不影响本轮）。
        /// </summary>
        internal static void RaiseLowMemory()
        {
            foreach (KeyValuePair<object, Action> pair in s_LowMemoryHandlers)
            {
                pair.Value?.Invoke();
            }
        }

        /// <summary>
        /// 归位到初始状态（GC 节流时间戳复位到 <see cref="float.MaxValue"/>）。
        /// </summary>
        internal static void Reset()
        {
            ResetDriveState();
            s_LowMemoryHandlers.Clear();
            LowMemorySubscribed = false;
        }

        /// <summary>
        /// 只归位维护驱动状态，不动低内存订阅台账（隔离世界关闭时使用）。
        /// </summary>
        internal static void ResetDriveState()
        {
            s_ForceUnloadUnusedAssets = false;
            s_ForceSystemUnloadUnusedAssets = false;
            s_PreorderUnloadUnusedAssets = false;
            s_PerformGCCollect = false;
            s_AsyncOperation = null;
            s_LastUnloadElapsedSeconds = 0f;
            s_LastGCCollectElapsedSeconds = float.MaxValue;
        }
    }
}
