namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 列表条目令牌：绑定异步结果时携带，用于丢弃“旧条目返回覆盖新数据”的迟到结果。
    /// </summary>
    /// <remarks>
    /// 令牌由 <c>UIListDataController.GetToken(index)</c> 在绑定瞬间签发；
    /// 任何集合变更或刷新都会推进代次，<c>IsTokenCurrent</c> 随之为假。
    /// </remarks>
    public readonly struct UIListItemToken
    {
        /// <summary>
        /// 构造条目令牌。
        /// </summary>
        /// <param name="revision">签发时的条目代次。</param>
        /// <param name="index">条目索引。</param>
        /// <param name="itemId">条目稳定键。</param>
        public UIListItemToken(int revision, int index, string itemId)
        {
            Revision = revision;
            Index = index;
            ItemId = itemId;
        }

        /// <summary>获取签发时的条目代次。</summary>
        public int Revision { get; }

        /// <summary>获取条目索引。</summary>
        public int Index { get; }

        /// <summary>获取条目稳定键。</summary>
        public string ItemId { get; }
    }
}
