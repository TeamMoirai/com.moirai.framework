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

        /// <summary>归位到初始状态（GC 节流时间戳复位到 <see cref="float.MaxValue"/>）。</summary>
        internal static void Reset()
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
