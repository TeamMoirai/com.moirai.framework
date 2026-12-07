namespace Moirai.Atropos.UI.Lists
{
    /// <summary>
    /// 列表共享缺省值：数据控制器与各后端视图共用同一默认模板标识，避免两侧各写一份。
    /// </summary>
    public static class UIListDefaults
    {
        /// <summary>默认模板标识（数据未提供模板时）。</summary>
        public const string DEFAULT_TEMPLATE_ID = "default";
    }
}
