namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 导航操作结果状态。
    /// </summary>
    public enum EUINavigationStatus : byte
    {
        /// <summary>成功。</summary>
        Success = 0,

        /// <summary>被后续导航取代或令牌取消。</summary>
        Cancelled = 1,

        /// <summary>路由守卫拒绝。</summary>
        GuardRejected = 2,

        /// <summary>页面窗口打开失败。</summary>
        OpenFailed = 3,

        /// <summary>目标页面不存在。</summary>
        NotFound = 4,
    }
}
