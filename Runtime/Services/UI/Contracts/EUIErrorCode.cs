namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// UI 结构化错误码。
    /// </summary>
    // ReSharper disable once InconsistentNaming
    public enum EUIErrorCode : ushort
    {
        /// <summary>无错误。</summary>
        None = 0,

        /// <summary>请求无效。</summary>
        InvalidRequest = 1,

        /// <summary>后端不可用。</summary>
        BackendUnavailable = 2,

        /// <summary>后端缺少所需能力。</summary>
        BackendCapabilityMissing = 3,

        /// <summary>视图资产缺失。</summary>
        ViewAssetMissing = 4,

        /// <summary>窗口不存在。</summary>
        WindowNotFound = 5,

        /// <summary>装载失败。</summary>
        LoadFailed = 6,

        /// <summary>操作超时。</summary>
        Timeout = 7,

        /// <summary>操作已取消。</summary>
        Cancelled = 8,

        /// <summary>动态绑定不可用。</summary>
        DynamicBindingUnavailable = 9,

        /// <summary>服务关停兜底：在途结果以此码收尾。</summary>
        Shutdown = 10,

        /// <summary>无展示能力：展示器未注入时返回。</summary>
        Unsupported = 11
    }
}
