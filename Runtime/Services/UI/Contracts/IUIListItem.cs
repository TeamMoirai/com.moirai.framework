namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 列表条目数据契约：稳定键与模板标识，供列表做回收、去重与多模板选择。
    /// </summary>
    /// <remarks>
    /// 业务数据模型可直接实现本接口；不便改模型时改由 <c>UIListDataController</c> 的选择器提供同义信息。
    /// 稳定键必须在一次数据版本内唯一，且同一业务实体在刷新后保持不变（用于旧异步结果丢弃）。
    /// </remarks>
    public interface IUIListItem
    {
        /// <summary>获取稳定条目键（同版本内唯一）。</summary>
        string ItemId { get; }

        /// <summary>获取模板标识；空值使用列表默认模板。</summary>
        string TemplateId { get; }
    }
}
