using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.UGUI.Controls;

namespace Moirai.Atropos.UI.UGUI.Binding
{
    /// <summary>
    /// UGUI 集合绑定落地器：把结构化变更翻译为列表控件的增量落地与转场钩子。
    /// </summary>
    /// <remarks>
    /// 只在 ObservableList 通知的同步窗口内读取 change（快照通知后立即归还池）；
    /// 非 UGUIListView 的 IListView 实现回退到 SetItemCount 水位语义。
    /// </remarks>
    public sealed class UGUICollectionBindDispatcher : ICollectionBindDispatcher
    {
        /// <inheritdoc />
        public void Reset<TItem>(object view, ObservableList<TItem> source)
        {
            if (source == null)
            {
                return;
            }

            if (view is UGUIListView listView)
            {
                listView.SetItemCount(source.Count);
                return;
            }

            if (view is IListView generic)
            {
                generic.SetItemCount(source.Count);
            }
        }

        /// <inheritdoc />
        public void Apply<TItem>(object view, ObservableList<TItem> source, CollectionChange<TItem> change)
        {
            if (!(view is UGUIListView listView))
            {
                if (view is IListView generic && source != null)
                {
                    generic.SetItemCount(source.Count);
                }

                return;
            }

            var index = change.Type == ECollectionChangeType.Remove ? change.OldIndex : change.NewIndex;
            listView.ApplyIncremental(change.Type, index, source != null ? source.Count : 0);
        }
    }
}
