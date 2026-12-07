using Moirai.Atropos.UI.Controls;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 列表集合绑定落地器（后端无关）：把结构化变更翻译为列表控件的增量落地。
    /// </summary>
    /// <remarks>
    /// 只在 ObservableList 通知的同步窗口内读取 change（快照通知后立即归还池），不缓存或跨帧持有。 <br />
    /// 实现 <see cref="IUIListViewVirtualization"/> 的列表走结构化落地，其余实现回退到
    /// <see cref="IListView.SetItemCount"/> 水位语义；本类不引用任何具体后端类型。
    /// </remarks>
    public class UIListViewBindDispatcher : ICollectionBindDispatcher
    {
        /// <inheritdoc />
        public void Reset<TItem>(object view, ObservableList<TItem> source)
        {
            if (source == null)
            {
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
            var index = change.Type == ECollectionChangeType.Remove ? change.OldIndex : change.NewIndex;
            if (view is IUIListViewVirtualization virtualized)
            {
                virtualized.ApplyIncremental(change.Type, index, source != null ? source.Count : 0);
                return;
            }

            if (view is IListView generic && source != null)
            {
                generic.SetItemCount(source.Count);
            }
        }
    }
}
