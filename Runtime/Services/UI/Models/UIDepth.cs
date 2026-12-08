using System;
using Moirai.Atropos;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 深度合成口径：逻辑深度 = 层级 × <see cref="LAYER_DEEP"/> + 层内序 × <see cref="WINDOW_DEEP"/>。
    /// </summary>
    /// <remarks>
    /// 业务侧按 2000/100 的数值空间设定（与旧静态门面的 LAYER_DEEP/WINDOW_DEEP 同值），
    /// 转场/特效 sortingOrder 不需改动。每层最多容纳 <see cref="WINDOW_DEEP"/> 个窗口；后端可用 <see cref="WindowDepthStride"/>
    /// 在同一段内为自己的子元素再分段。
    /// </remarks>
    public static class UIDepth
    {
        /// <summary>每个层级的深度段大小。</summary>
        public const int LAYER_DEEP = 2000;

        /// <summary>每个窗口的深度档大小。</summary>
        public const int WINDOW_DEEP = 100;

        /// <summary>
        /// 合成逻辑深度。
        /// </summary>
        /// <param name="layer">窗口层级。</param>
        /// <param name="orderInLayer">层内序（该层内第几个窗口，从 0 起）。</param>
        /// <returns>逻辑深度。</returns>
        public static int Compose(int layer, int orderInLayer)
        {
            return layer * LAYER_DEEP + orderInLayer * WINDOW_DEEP;
        }

        /// <summary>
        /// 解出深度所属层级。
        /// </summary>
        /// <param name="depth">逻辑深度。</param>
        /// <returns>层级；负深度归 0 层。</returns>
        public static int LayerOf(int depth)
        {
            return depth <= 0 ? 0 : depth / LAYER_DEEP;
        }

        /// <summary>
        /// 解出深度在层内的序位。
        /// </summary>
        /// <param name="depth">逻辑深度。</param>
        /// <returns>层内序。</returns>
        public static int OrderInLayerOf(int depth)
        {
            return depth <= 0 ? 0 : depth % LAYER_DEEP / WINDOW_DEEP;
        }
    }

}
