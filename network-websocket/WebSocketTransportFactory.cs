namespace Moirai.Atropos.Runtime
{
    /// <summary>WebSocket 传输工厂：向 Core 传输注册表登记 websocket 传输实现。</summary>
    public sealed class WebSocketTransportFactory : ITransportFactory
    {
        /// <inheritdoc />
        public string TransportId => NetworkTransportIds.WebSocket;

        /// <inheritdoc />
        public ITransport Create() => new WebSocketTransport();

        /// <summary>向 Core 传输插件登记表登记 WebSocket 工厂（重复调用幂等）。</summary>
        public static void Register()
        {
            NetworkTransportPlugins.Register(new WebSocketTransportFactory());
        }
    }
}
