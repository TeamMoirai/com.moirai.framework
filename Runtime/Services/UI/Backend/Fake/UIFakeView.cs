using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// 假视图：无渲染落地的 IUIView 测试替身，记录销毁态与最后一次下压的深度/交互位。
    /// </summary>
    public sealed class UIFakeView : IUIView
    {
        /// <summary>获取视图是否已销毁。</summary>
        public bool Destroyed { get; private set; }

        /// <summary>获取最后一次设置的可见性。</summary>
        public bool Visible { get; private set; } = true;

        /// <summary>获取最后一次下压的逻辑深度；未下压为 -1。</summary>
        public int Depth { get; private set; } = -1;

        /// <summary>获取最后一次下压的可交互位。</summary>
        public bool Interactable { get; private set; } = true;

        /// <inheritdoc />
        public void SetVisible(bool visible)
        {
            Visible = visible;
        }

        /// <inheritdoc />
        public void SetDepth(int depth)
        {
            Depth = depth;
        }

        /// <inheritdoc />
        public void SetInteractable(bool interactable)
        {
            Interactable = interactable;
        }

        /// <inheritdoc />
        public void ApplySafeArea(float left, float top, float right, float bottom)
        {
        }

        /// <inheritdoc />
        public void Park()
        {
            Visible = false;
        }

        /// <inheritdoc />
        public void Destroy()
        {
            Destroyed = true;
        }

        /// <inheritdoc />
        public void SnapTransition()
        {
        }
    }
}
