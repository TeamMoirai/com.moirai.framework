using Moirai.Atropos.UI.Contracts;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>
    /// UITK 子视图：包裹模板实例化的 <see cref="VisualElement"/>，显隐与销毁落到元素层级。
    /// </summary>
    public sealed class UITKWidgetView : IUIWidgetView
    {
        /// <summary>视图根元素。</summary>
        private readonly VisualElement _root;

        /// <summary>所属宿主；销毁时回告移出列表。</summary>
        private readonly UITKHost _owner;

        /// <summary>
        /// 构造 UITK 子视图。
        /// </summary>
        /// <param name="root">视图根元素。</param>
        /// <param name="owner">所属宿主；独立构造（测试）时可为空。</param>
        public UITKWidgetView(VisualElement root, UITKHost owner)
        {
            _root = root;
            _owner = owner;
        }

        /// <summary>获取视图根元素。</summary>
        public VisualElement Root => _root;

        /// <inheritdoc />
        object IUIWidgetView.Root => _root;

        /// <inheritdoc />
        public void SetActive(bool active)
        {
            _root.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <inheritdoc />
        public void Destroy()
        {
            _root.RemoveFromHierarchy();
            _owner?.OnWidgetDestroyed(this);
        }
    }
}
