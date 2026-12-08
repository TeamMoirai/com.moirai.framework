using FairyGUI;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Plugin.FairyGUI
{
    /// <summary>
    /// FairyGUI 子视图：包裹模板实例化的 <see cref="GObject"/>，显隐与销毁落到组件层级。
    /// </summary>
    public sealed class FairyGUIWidgetView : IUIWidgetView
    {
        /// <summary>视图根组件。</summary>
        private readonly GObject _content;

        /// <summary>所属宿主；销毁时回告移出列表。</summary>
        private readonly FairyGUIHost _owner;

        /// <summary>
        /// 构造 FairyGUI 子视图。
        /// </summary>
        /// <param name="content">视图根组件。</param>
        /// <param name="owner">所属宿主；独立构造（测试）时可为空。</param>
        internal FairyGUIWidgetView(GObject content, FairyGUIHost owner)
        {
            _content = content;
            _owner = owner;
        }

        /// <summary>获取视图根组件。</summary>
        public GObject Content => _content;

        /// <inheritdoc />
        object IUIWidgetView.Root => _content;

        /// <inheritdoc />
        public void SetActive(bool active)
        {
            if (_content != null && _content.displayObject != null)
            {
                _content.visible = active;
            }
        }

        /// <inheritdoc />
        public void Destroy()
        {
            if (_content != null && _content.displayObject != null)
            {
                _content.RemoveFromParent();
                _content.Dispose();
            }

            _owner?.OnWidgetDestroyed(this);
        }
    }
}
