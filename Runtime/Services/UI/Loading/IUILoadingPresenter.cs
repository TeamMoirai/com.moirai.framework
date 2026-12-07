using System;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// Loading 展示载荷：引用计数与层级。
    /// </summary>
    public readonly struct UILoadingVisual
    {
        /// <summary>获取当前引用计数。</summary>
        public int ActiveCount { get; }

        /// <summary>获取目标层级。</summary>
        public EUILayer Layer { get; }

        /// <summary>
        /// 构造展示载荷。
        /// </summary>
        /// <param name="activeCount">引用计数。</param>
        /// <param name="layer">层级。</param>
        public UILoadingVisual(int activeCount, EUILayer layer)
        {
            ActiveCount = activeCount;
            Layer = layer;
        }
    }

    /// <summary>
    /// Loading 展示器能力缝：视觉呈现由应用/Samples 提供，Core 无视觉资源。
    /// </summary>
    /// <remarks>
    /// 计数归零（或满足最短展示后）才 <see cref="HideLoading"/>；ShowLoading 可重复收到（计数回升）。
    /// </remarks>
    public interface IUILoadingPresenter
    {
        /// <summary>
        /// 展示或刷新 Loading 视觉。
        /// </summary>
        /// <param name="visual">展示载荷。</param>
        void ShowLoading(UILoadingVisual visual);

        /// <summary>
        /// 收起 Loading 视觉。
        /// </summary>
        void HideLoading();
    }
}
