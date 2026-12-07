namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 集合绑定增量落地端口：把 <see cref="CollectionChange{TItem}"/> 翻译成目标控件的资源装载与转场动作。
    /// </summary>
    /// <remarks>
    /// 放 Binding 程序集（零 Unity 依赖），视图以 <c>object</c> 传入，避免 Binding 反向依赖 Controls。
    /// 消费方只在通知同步窗口内读取 change（ObservableList 通知后立即归还池化快照），不得缓存或跨帧持有。
    /// 未注入时生成代码回退到旧的 SetItemCount 水位语义，行为完全兼容。
    /// </remarks>
    public interface ICollectionBindDispatcher
    {
        /// <summary>
        /// 初始全量落地：按当前列表重建目标视图。
        /// </summary>
        /// <typeparam name="TItem">项类型。</typeparam>
        /// <param name="view">目标视图（UGUI 侧为 IListView）。</param>
        /// <param name="source">源列表。</param>
        void Reset<TItem>(object view, ObservableList<TItem> source);

        /// <summary>
        /// 增量落地一次结构化变更。
        /// </summary>
        /// <typeparam name="TItem">项类型。</typeparam>
        /// <param name="view">目标视图（UGUI 侧为 IListView）。</param>
        /// <param name="source">源列表。</param>
        /// <param name="change">本次变更；只在同步窗口内有效。</param>
        void Apply<TItem>(object view, ObservableList<TItem> source, CollectionChange<TItem> change);
    }
}
