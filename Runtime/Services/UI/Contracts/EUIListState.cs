namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 列表数据状态：驱动空态、首载、加载更多与错误视图（§11.5）。
    /// </summary>
    public enum EUIListState
    {
        /// <summary>无数据且无在途请求。</summary>
        Empty = 0,

        /// <summary>首次加载中（当前无数据）。</summary>
        InitialLoading = 1,

        /// <summary>有数据且空闲（可能还有更多页）。</summary>
        Loaded = 2,

        /// <summary>有数据且正在加载更多。</summary>
        LoadingMore = 3,

        /// <summary>加载更多失败；数据保留。</summary>
        LoadMoreError = 4,

        /// <summary>首次加载失败；无数据。</summary>
        Error = 5,

        /// <summary>已到末页，无更多数据。</summary>
        NoMoreData = 6
    }
}
