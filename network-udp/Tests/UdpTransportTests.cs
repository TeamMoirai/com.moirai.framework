using System;
using System.Threading;
using System.Threading.Tasks;
using Moirai.Atropos.Runtime;
using NUnit.Framework;

namespace Moirai.Plugin.NetworkUdp.Tests
{
    [TestFixture]
    public sealed class UdpTransportTests
    {
        [TearDown]
        public void TearDown()
        {
            NetworkTransportPlugins.Clear();
        }

        [Test]
        public void Factory_ExposesUdpTransportIdAndCreatesTransport()
        {
            var factory = new UdpTransportFactory();
            Assert.AreEqual(NetworkTransportIds.Udp, factory.TransportId);

            ITransport transport = factory.Create();
            Assert.IsInstanceOf<UdpTransport>(transport);
            Assert.AreEqual(NetworkTransportIds.Udp, transport.TransportId);
            Assert.AreEqual(ENetworkTransportState.Created, transport.State);
        }

        [Test]
        public void Register_RegistersFactoryIntoPluginRegistry()
        {
            UdpTransportFactory.Register();

            ITransportFactory[] factories = NetworkTransportPlugins.GetFactories();
            Assert.AreEqual(1, factories.Length);
            Assert.AreEqual(NetworkTransportIds.Udp, factories[0].TransportId);
        }

        [Test]
        public void ConnectAsync_RejectsWrongTransportAndInvalidEndpoint()
        {
            var transport = new UdpTransport();
            Assert.Throws<NetworkException>(() => transport.ConnectAsync(default).AsTask().GetAwaiter().GetResult());
            NetworkException error = Assert.Throws<NetworkException>(() => transport.ConnectAsync(
                new NetworkEndpoint("127.0.0.1", 7777, NetworkTransportIds.Tcp)).AsTask().GetAwaiter().GetResult());
            Assert.AreEqual(ENetworkErrorCode.NotSupported, error.ErrorCode);
        }

        [Test]
        public void SendAsync_BeforeConnect_ThrowsNotConnected()
        {
            var transport = new UdpTransport();
            NetworkException error = Assert.Throws<NetworkException>(
                () => transport.SendAsync(new byte[] { 1 }).AsTask().GetAwaiter().GetResult());
            Assert.AreEqual(ENetworkErrorCode.NotConnected, error.ErrorCode);
        }

        [Test]
        public void CloseAsync_IsIdempotentAndNotifiesOnce()
        {
            var transport = new UdpTransport();
            int closedCount = 0;
            transport.Closed = (_, __) => closedCount++;

            Assert.DoesNotThrow(() => transport.CloseAsync().AsTask().GetAwaiter().GetResult());
            Assert.DoesNotThrow(() => transport.CloseAsync().AsTask().GetAwaiter().GetResult());
            Assert.AreEqual(ENetworkTransportState.Closed, transport.State);
            Assert.AreEqual(1, closedCount);
        }
    }
}
