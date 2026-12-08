namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 窗口生命周期状态。
    /// </summary>
    public enum EUIWindowState : byte
    {
        /// <summary>尚未进入生命周期。</summary>
        None = 0,
        /// <summary>正在装载。</summary>
        Loading = 1,
        /// <summary>已就绪。</summary>
        Ready = 2,
        /// <summary>正在开启。</summary>
        Opening = 3,
        /// <summary>已开启。</summary>
        Opened = 4,
        /// <summary>正在关闭。</summary>
        Closing = 5,
        /// <summary>已停放。</summary>
        Parked = 6,
        /// <summary>已销毁。</summary>
        Destroyed = 7,
        /// <summary>已失败。</summary>
        Failed = 8,
        /// <summary>已取消。</summary>
        Cancelled = 9
    }
}
