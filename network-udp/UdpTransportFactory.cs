using System;

namespace Moirai.Atropos.Runtime
{
    /// <summary>UDP 传输工厂：向 Core 传输注册表登记 udp 传输实现。</summary>
    public sealed class UdpTransportFactory : ITransportFactory
    {
        /// <inheritdoc />
        public string TransportId => NetworkTransportIds.Udp;

        /// <inheritdoc />
        public ITransport Create() => new UdpTransport();

        /// <summary>向 Core 传输插件登记表登记 UDP 工厂（重复调用幂等）。</summary>
        public static void Register()
        {
            NetworkTransportPlugins.Register(new UdpTransportFactory());
        }
    }
}
