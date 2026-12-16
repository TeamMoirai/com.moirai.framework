using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Controls
{
    /// <summary>
    /// 列表虚拟化能力（可选）：多模板、网格、可见区间回收与状态视图；由各后端按能力实现。
    /// </summary>
    /// <remarks>
    /// <see cref="IListView"/> 只保留水位语义以兼容旧实现；支持虚拟化的后端额外实现本接口， <br />
    /// 集合落地器优先按本接口下发结构化变更，未实现时回退 <see cref="IListView.SetItemCount"/>。
    /// </remarks>
    public interface IUIListViewVirtualization
    {
        /// <summary>获取或设置是否启用虚拟化模式。</summary>
        bool Virtualize { get; set; }

        /// <summary>获取当前激活（已物化）的条目实例数量。</summary>
        int ActiveItemCount { get; }

        /// <summary>
        /// 刷新可见区间；是否重绑当前可见项由实现决定。
        /// </summary>
        /// <param name="force">是否强制重排当前可见项。</param>
        void RefreshVisible(bool force = false);

        /// <summary>
        /// 按当前单元格/列数重算布局并强制刷新。
        /// </summary>
        void Relayout();

        /// <summary>
        /// 切换列表状态视图。
        /// </summary>
        /// <param name="state">目标状态。</param>
        void SetState(EUIListState state);

        /// <summary>
        /// 增量落地一次集合变更。
        /// </summary>
        /// <param name="changeType">变更类型。</param>
        /// <param name="index">变更索引。</param>
        /// <param name="newCount">变更后项数量。</param>
        void ApplyIncremental(ECollectionChangeType changeType, int index, int newCount);
    }
}
