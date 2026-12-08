namespace Moirai.Atropos.UI.Controls
{
    /// <summary>
    /// 列表控件契约：虚拟化与数据由 DataDisplay 承担，本契约只提供项容器承载与数量水位。
    /// </summary>
    /// <remarks>
    /// 列表增量应用（CollectionChange 转发）经绑定子项目的集合适配接入，不在本契约内全量重建。
    /// </remarks>
    public interface IListView
    {
        /// <summary>获取列表当前项数量。</summary>
        int ItemCount { get; }

        /// <summary>
        /// 设置列表项数量水位；后端负责按需取回项容器。
        /// </summary>
        /// <param name="count">目标项数量。</param>
        void SetItemCount(int count);

        /// <summary>
        /// 取指定索引的项容器（UGUI 为 Transform，UITK 为 VisualElement）。
        /// </summary>
        /// <param name="index">项索引。</param>
        /// <returns>项容器对象；越界为 <c>null</c>。</returns>
        object GetItemRoot(int index);
    }
}
