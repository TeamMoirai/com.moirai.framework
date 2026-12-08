namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 列表拖拽排序请求：提交前交给业务裁决。
    /// </summary>
    public readonly struct UIListReorderRequest
    {
        /// <summary>
        /// 构造排序请求。
        /// </summary>
        /// <param name="fromIndex">起始索引。</param>
        /// <param name="toIndex">目标索引（移动后的最终位置）。</param>
        /// <param name="itemId">条目稳定键；业务未提供时为 <c>null</c>。</param>
        public UIListReorderRequest(int fromIndex, int toIndex, string itemId)
        {
            FromIndex = fromIndex;
            ToIndex = toIndex;
            ItemId = itemId;
        }

        /// <summary>获取起始索引。</summary>
        public int FromIndex { get; }

        /// <summary>获取目标索引。</summary>
        public int ToIndex { get; }

        /// <summary>获取条目稳定键；未提供为 <c>null</c>。</summary>
        public string ItemId { get; }

        /// <summary>获取是否构成一次真实移动（起止索引不同）。</summary>
        public bool IsMove => FromIndex != ToIndex;
    }

    /// <summary>
    /// 列表拖拽排序裁决：返回假则拒绝本次排序，视觉与数据顺序回滚。
    /// </summary>
    /// <remarks>裁决必须同步且快速；需要服务端确认时先放行本地顺序，再由业务在提交后同步。</remarks>
    public interface IUIListReorderHandler
    {
        /// <summary>
        /// 判断本次排序是否允许。
        /// </summary>
        /// <param name="request">排序请求。</param>
        /// <returns>允许为真。</returns>
        bool CanReorder(UIListReorderRequest request);
    }
}
