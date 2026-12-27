using UnityEngine.Scripting.APIUpdating;
using System;

namespace Moirai.Atropos.ConfigTable
{
    /// <summary>
    /// 默认配置表后端：未安装游戏侧生成代码时的兜底实现，不提供任何查表能力。
    /// </summary>
    /// <remarks>
    /// 服务后端（<see cref="IConfigTableService"/> 契约实现）：由容器注册并驱动生命周期，经 <c>GameServices</c> 按契约解析。 <br />
    /// 不实现任何能力接口：消费方按能力协商时各自降级并只提示一次，这里不再逐调用报错。
    /// </remarks>
    [Serializable]
    [ProviderDisplay(title: "默认（兜底）", description: "未生成游戏侧配置代码时的占位：不提供查表能力，消费方各自降级")]
    [MovedFrom(true, "Moirai.Atropos.ConfigTable", "Moirai.Atropos", "DefaultConfigTableHandler")]
    internal sealed class DefaultConfigTableBackend : ServiceBase, IConfigTableService
    {
        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;

        /// <inheritdoc />
        protected override void OnShutdown()
        {
            // 槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽
            if (State >= EServiceState.ShuttingDown)
            {
                ConfigTableService.InvalidateHandler(this);
            }
        }
    }
}
