namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 保存一次视图装载请求的窗口标识、后端标识与资产位置。
    /// </summary>
    public readonly struct UIViewLoadRequest
    {
        /// <summary>获取窗口标识。</summary>
        public string WindowId { get; }

        /// <summary>获取后端标识。</summary>
        public string BackendId { get; }

        /// <summary>获取视图资产位置。</summary>
        public string AssetLocation { get; }

        /// <summary>获取视图是否从内置资源装载。</summary>
        public bool FromResources { get; }

        /// <summary>
        /// 构造视图装载请求。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="backendId">后端标识。</param>
        /// <param name="assetLocation">视图资产位置。</param>
        /// <param name="fromResources">是否从内置资源装载。</param>
        public UIViewLoadRequest(string windowId, string backendId, string assetLocation,
            bool fromResources = false)
        {
            WindowId = windowId;
            BackendId = backendId;
            AssetLocation = assetLocation;
            FromResources = fromResources;
        }
    }
}
