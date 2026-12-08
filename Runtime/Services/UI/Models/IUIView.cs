namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 后端窗口视图句柄，封装显隐、深度、交互、安全区、停放与销毁能力。
    /// </summary>
    public interface IUIView
    {
        /// <summary>
        /// 设置窗口视图的可见性。
        /// </summary>
        /// <param name="visible">是否可见。</param>
        void SetVisible(bool visible);

        /// <summary>
        /// 设置窗口视图的逻辑深度：按 <see cref="UIDepth"/> 合成口径（层级 × <see cref="UIDepth.LAYER_DEEP"/> + 层内序 × <br />
        /// <see cref="UIDepth.WINDOW_DEEP"/>），
        /// 由 Core 统一分配；后端把它映射到自己的排序空间（UGUI 直写 sortingOrder，UITK 可按自己基址偏移）。
        /// </summary>
        /// <param name="depth">逻辑深度。</param>
        void SetDepth(int depth);

        /// <summary>
        /// 设置窗口视图是否可交互。
        /// </summary>
        /// <param name="interactable">是否可交互。</param>
        void SetInteractable(bool interactable);

        /// <summary>
        /// 应用安全区边距。
        /// </summary>
        /// <param name="left">左侧安全边距。</param>
        /// <param name="top">顶部安全边距。</param>
        /// <param name="right">右侧安全边距。</param>
        /// <param name="bottom">底部安全边距。</param>
        void ApplySafeArea(float left, float top, float right, float bottom);

        /// <summary>
        /// 停放视图：隐藏并缓存实例，等待复用。
        /// </summary>
        void Park();

        /// <summary>
        /// 销毁视图并释放后端资源。
        /// </summary>
        void Destroy();

        /// <summary>
        /// 跳过转场动画，直接落到目标状态。
        /// </summary>
        void SnapTransition();
    }
}
