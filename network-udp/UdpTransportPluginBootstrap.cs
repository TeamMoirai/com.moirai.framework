using Moirai.Atropos.Runtime;

namespace Moirai.Plugin.NetworkUdp
{
    /// <summary>
    /// UDP 插件启动登记：程序集加载时把 UDP 工厂登记到 Core 传输插件表。
    /// </summary>
    /// <remarks>
    /// 通过 <see cref="MoiraiBootstrap"/> 的 SubsystemRegistration 阶段登记，由 Adapter 统一触发； <br />
    /// 不直接写引擎启动钩子，Core/业务无需引用插件类型。
    /// </remarks>
    internal static class UdpTransportPluginBootstrap
    {
        internal const string BootstrapId = "plugin.network-udp.register";

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnSubsystemRegistration()
        {
            MoiraiBootstrap.Register(EBootstrapStage.SubsystemRegistration, 0, BootstrapId, UdpTransportFactory.Register);
        }
    }
}
