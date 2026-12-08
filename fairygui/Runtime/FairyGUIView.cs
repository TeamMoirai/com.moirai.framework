using FairyGUI;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Plugin.FairyGUI
{
    /// <summary>
    /// FairyGUI 窗口视图：包装一个 <see cref="GObject"/>，映射显隐、深度、交互与停放。
    /// </summary>
    public sealed class FairyGUIView : IUIView
    {
        /// <summary>视图根组件。</summary>
        private readonly GObject _content;

        /// <summary>所属宿主。</summary>
        private readonly FairyGUIHost _host;

        /// <summary>逻辑深度。</summary>
        internal int Depth { get; private set; }

        /// <summary>获取视图根组件。</summary>
        public GObject Content => _content;

        /// <summary>内容是否仍可安全访问；Stage 随场景销毁后 displayObject 可能已为空。</summary>
        private bool HasLiveContent => _content != null && _content.displayObject != null
            && _content.displayObject.gameObject != null;

        /// <summary>
        /// 构造视图。
        /// </summary>
        /// <param name="content">视图根组件。</param>
        /// <param name="host">所属宿主。</param>
        internal FairyGUIView(GObject content, FairyGUIHost host)
        {
            _content = content;
            _host = host;
        }

        /// <inheritdoc />
        public void SetVisible(bool visible)
        {
            if (HasLiveContent)
            {
                _content.visible = visible;
            }
        }

        /// <inheritdoc />
        public void SetDepth(int depth)
        {
            Depth = depth;
            _host.ApplyDepthOrder();
        }

        /// <inheritdoc />
        public void SetInteractable(bool interactable)
        {
            if (HasLiveContent)
            {
                _content.touchable = interactable;
            }
        }

        /// <inheritdoc />
        /// <remarks>FairyGUI 由 GRoot 统一缩放，安全区暂不额外偏移。</remarks>
        public void ApplySafeArea(float left, float top, float right, float bottom)
        {
        }

        /// <inheritdoc />
        public void Park()
        {
            SetVisible(false);
        }

        /// <inheritdoc />
        public void Destroy()
        {
            _host.RemoveView(this);
            DestroyInternal();
        }

        /// <summary>
        /// 宿主关停时的内部销毁：不回头修改视图表。
        /// </summary>
        internal void DestroyInternal()
        {
            if (_content == null)
            {
                return;
            }

            _content.RemoveFromParent();
            _content.Dispose();
        }

        /// <inheritdoc />
        public void SnapTransition()
        {
        }
    }
}
