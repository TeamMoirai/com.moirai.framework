namespace Moirai.Atropos.ConfigTable
{
    /// <summary>
    /// 配置表服务契约：配置表后端的容器注册键，本身不声明查表能力。
    /// </summary>
    /// <remarks>
    /// 配置表由什么方案生成、能查什么各工程不同，查表能力因此按<b>能力接口</b>另行声明、由消费方按需协商： <br />
    /// 多语言（<see cref="IConfigTableLocalizationCapability"/>）、窗口地址（<see cref="IConfigTableUIWindowCapability"/>）与图标（<see cref="IConfigTableSpriteCapability"/>）。 <br />
    /// 默认实现为 <see cref="DefaultConfigTableBackend"/>（不提供任何能力），在 <see cref="ConfigTableServiceSettings"/> 中替换； <br />
    /// 游戏侧自定义后端经 <see cref="ConfigTableServiceSettings"/> 的 Provider 下拉选定并随资产序列化装配。 <br />
    /// 实现约束：实现类须继承 <see cref="Moirai.Atropos.ServiceBase"/>（绑定即注册进容器，生命周期由容器拓扑驱动）。
    /// </remarks>
    public interface IConfigTableService
    {
    }
}
