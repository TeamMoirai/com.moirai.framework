using System.Collections.Generic;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 一页列表数据的返回结果：条目、下一页游标与是否还有更多。
    /// </summary>
    /// <typeparam name="TItem">条目类型。</typeparam>
    public readonly struct UIPageResult<TItem>
    {
        /// <summary>
        /// 构造一页数据结果。
        /// </summary>
        /// <param name="items">本页条目；空引用按空页处理。</param>
        /// <param name="nextCursor">下一页游标；<c>null</c> 表示无更多。</param>
        /// <param name="hasMore">是否还有更多页。</param>
        public UIPageResult(IReadOnlyList<TItem> items, string nextCursor, bool hasMore)
        {
            Items = items ?? System.Array.Empty<TItem>();
            NextCursor = nextCursor;
            HasMore = hasMore;
        }

        /// <summary>获取本页条目。</summary>
        public IReadOnlyList<TItem> Items { get; }

        /// <summary>获取下一页游标；<c>null</c> 表示无更多。</summary>
        public string NextCursor { get; }

        /// <summary>获取是否还有更多页。</summary>
        public bool HasMore { get; }
    }
}
