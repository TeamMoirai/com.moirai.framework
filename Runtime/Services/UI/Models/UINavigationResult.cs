namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 以导航状态与页面窗口表达导航操作结果；失败时窗口为空。
    /// </summary>
    public readonly struct UINavigationResult
    {
        /// <summary>获取导航结果状态。</summary>
        public EUINavigationStatus Status { get; }

        /// <summary>获取成功时提交的页面窗口；失败时为 <c>null</c>。</summary>
        public UIWindow Window { get; }

        /// <summary>获取结果窗口句柄；失败时为无效句柄。</summary>
        public UIWindowHandle WindowHandle => Window?.Handle ?? default;

        /// <summary>获取导航是否成功。</summary>
        public bool IsSuccess => Status == EUINavigationStatus.Success && Window != null;

        /// <summary>
        /// 构造导航结果。
        /// </summary>
        /// <param name="status">导航结果状态。</param>
        /// <param name="window">成功时提交的页面窗口；失败时忽略该参数。</param>
        public UINavigationResult(EUINavigationStatus status, UIWindow window)
        {
            Status = status;
            Window = status == EUINavigationStatus.Success ? window : null;
        }
    }
}
