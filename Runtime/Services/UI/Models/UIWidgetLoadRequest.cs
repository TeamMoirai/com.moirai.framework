namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 一次子视图（Widget）装载请求：模板标识、资产位置与挂载槽位。
    /// </summary>
    /// <remarks>
    /// 挂载槽位由父 Binder 声明并经后端宿主解析：UGUI 传父节点 <c>Transform</c>，UITK 传父级容器；
    /// 空槽位表示使用宿主/父 Widget 的默认挂载根。Widget 不进窗口栈，也不参与导航与缓存 TTL。
    /// </remarks>
    public sealed class UIWidgetLoadRequest
    {
        /// <summary>
        /// 构造子视图装载请求。
        /// </summary>
        /// <param name="templateId">模板标识（池化分桶与诊断用；同一模板可多实例）。</param>
        /// <param name="assetLocation">模板资产位置。</param>
        /// <param name="mountRoot">挂载槽位；空值使用父级默认挂载根。</param>
        /// <param name="fromResources">是否从内置 Resources 装载。</param>
        public UIWidgetLoadRequest(string templateId, string assetLocation, object mountRoot = null,
            bool fromResources = false)
        {
            TemplateId = templateId;
            AssetLocation = assetLocation;
            MountRoot = mountRoot;
            FromResources = fromResources;
        }

        /// <summary>获取模板标识。</summary>
        public string TemplateId { get; }

        /// <summary>获取模板资产位置。</summary>
        public string AssetLocation { get; }

        /// <summary>获取挂载槽位；空值使用父级默认挂载根。</summary>
        public object MountRoot { get; }

        /// <summary>获取是否从内置 Resources 装载。</summary>
        public bool FromResources { get; }
    }
}
