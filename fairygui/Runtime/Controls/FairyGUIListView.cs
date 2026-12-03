using FairyGUI;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Atropos.UI.FairyGUI.Controls
{
    /// <summary>FairyGUI 列表控件：封装 <see cref="GList"/> 的数量水位与项容器。</summary>
    public sealed class FairyGUIListView : IListView
    {
        /// <summary>目标列表组件。</summary>
        private readonly GList _list;

        /// <summary>构造列表控件。</summary>
        /// <param name="list">目标列表组件。</param>
        public FairyGUIListView(GList list)
        {
            _list = list;
        }

        /// <summary>获取目标列表组件。</summary>
        public GList Target => _list;

        /// <inheritdoc />
        public int ItemCount => _list != null ? _list.numItems : 0;

        /// <inheritdoc />
        public void SetItemCount(int count)
        {
            if (_list != null)
            {
                _list.numItems = count;
            }
        }

        /// <inheritdoc />
        public object GetItemRoot(int index)
        {
            if (_list == null || index < 0 || index >= _list.numItems)
            {
                return null;
            }

            return _list.GetChildAt(index);
        }
    }
}
