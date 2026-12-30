using System;
using System.Collections.Generic;

namespace Moirai.Atropos.Runtime
{
    /// <summary>
    /// 传输插件登记表：网络传输插件（UDP/WebSocket 等）安装后向此登记工厂，
    /// 业务侧按端点传输标识取用。
    /// </summary>
    /// <remarks>
    /// 未登记对应传输时，连接请求按 <see cref="ENetworkErrorCode.NotSupported"/> 处理。 <br />
    /// 登记幂等：同一传输标识重复登记以最后一次为准。
    /// </remarks>
    public static class NetworkTransportPlugins
    {
        private static readonly Dictionary<string, ITransportFactory> s_Factories =
            new Dictionary<string, ITransportFactory>(StringComparer.Ordinal);

        /// <summary>登记（或覆盖）一个传输工厂。</summary>
        /// <param name="factory">要登记的工厂。</param>
        public static void Register(ITransportFactory factory)
        {
            if (factory == null || string.IsNullOrEmpty(factory.TransportId)) return;

            s_Factories[factory.TransportId] = factory;
        }

        /// <summary>按传输标识取工厂；未登记时返回 false。</summary>
        /// <param name="transportId">传输类型标识。</param>
        /// <param name="factory">取到的工厂。</param>
        public static bool TryGetFactory(string transportId, out ITransportFactory factory)
        {
            return s_Factories.TryGetValue(transportId, out factory);
        }

        /// <summary>取全部已登记工厂（测试与诊断用）。</summary>
        public static ITransportFactory[] GetFactories()
        {
            var snapshot = new ITransportFactory[s_Factories.Count];
            s_Factories.Values.CopyTo(snapshot, 0);
            return snapshot;
        }

        /// <summary>清空登记表（测试隔离用）。</summary>
        public static void Clear() => s_Factories.Clear();
    }
}
