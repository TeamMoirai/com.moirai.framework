using Moirai.Atropos.Runtime;

namespace Moirai.Plugin.NetworkWebSocket
{
    /// <summary>
    /// WebSocket 插件启动登记：程序集加载时把 WebSocket 工厂登记到 Core 传输插件表。
    /// </summary>
    internal static class WebSocketTransportPluginBootstrap
    {
        internal const string BootstrapId = "plugin.network-websocket.register";

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnSubsystemRegistration()
        {
            MoiraiBootstrap.Register(EBootstrapStage.SubsystemRegistration, 0, BootstrapId, WebSocketTransportFactory.Register);
        }
    }
}
