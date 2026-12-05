namespace Moirai.Atropos.ConfigTable
{
    /// <summary>
    /// 配置表设置取数口：门面不直接引用设置类型。
    /// </summary>
    internal static class ConfigTableSettingsPolicy
    {
        /// <summary>设置里配置的处理器（编辑器预览在服务未注册时直读）。</summary>
        internal static IConfigTableService ConfiguredHandler => ConfigTableServiceSettings.ConfigTableServiceHandler;
    }
}
