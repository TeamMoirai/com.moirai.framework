using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音效外观分部：混音快照。
    /// </summary>
    public static partial class AudioService
    {
        #region 混音快照 [MIX SNAPSHOT]

        /// <summary>
        /// 请求混音快照切换（优先级保护，低优先级不可打断高优先级）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool RequestMixSnapshot(EMixSnapshot snapshot, float blendSeconds = -1f, bool force = false) =>
            AudioMixController.Request(snapshot, blendSeconds, force);

        /// <summary>
        /// 回到默认混音快照。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ResetMixSnapshot(float blendSeconds = -1f) =>
            AudioMixController.ResetToDefault(blendSeconds);

        /// <summary>当前混音快照状态。</summary>
        public static EMixSnapshot CurrentMixSnapshot => AudioMixController.Current;

        #endregion 混音快照 [MIX SNAPSHOT]
    }
}
