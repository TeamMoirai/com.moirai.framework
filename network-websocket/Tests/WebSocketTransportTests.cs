using System;
using Moirai.Atropos.Runtime;
using NUnit.Framework;

namespace Moirai.Plugin.NetworkWebSocket.Tests
{
    [TestFixture]
    public sealed class WebSocketTransportTests
    {
        [TearDown]
        public void TearDown()
        {
            NetworkTransportPlugins.Clear();
        }

        [Test]
        public void Factory_ExposesWebSocketTransportIdAndCreatesTransport()
        {
            var factory = new WebSocketTransportFactory();
            Assert.AreEqual(NetworkTransportIds.WebSocket, factory.TransportId);

            ITransport transport = factory.Create();
            Assert.IsInstanceOf<WebSocketTransport>(transport);
            Assert.AreEqual(NetworkTransportIds.WebSocket, transport.TransportId);
            Assert.AreEqual(ENetworkTransportState.Created, transport.State);
        }

        [Test]
        public void Register_RegistersFactoryIntoPluginRegistry()
        {
            WebSocketTransportFactory.Register();

            ITransportFactory[] factories = NetworkTransportPlugins.GetFactories();
            Assert.AreEqual(1, factories.Length);
            Assert.AreEqual(NetworkTransportIds.WebSocket, factories[0].TransportId);
        }

        [Test]
        public void ConnectAsync_RejectsInvalidHostUrlAndWrongTransport()
        {
            var transport = new WebSocketTransport();
            NetworkException invalidEndpoint = Assert.Throws<NetworkException>(
                () => transport.ConnectAsync(default).AsTask().GetAwaiter().GetResult());
            Assert.AreEqual(ENetworkErrorCode.InvalidEndpoint, invalidEndpoint.ErrorCode);

            NetworkException wrongTransport = Assert.Throws<NetworkException>(
                () => transport.ConnectAsync(new NetworkEndpoint("ws://127.0.0.1:7777", 7777, NetworkTransportIds.Tcp)).AsTask().GetAwaiter().GetResult());
            Assert.AreEqual(ENetworkErrorCode.NotSupported, wrongTransport.ErrorCode);

            NetworkException badUrl = Assert.Throws<NetworkException>(
                () => transport.ConnectAsync(new NetworkEndpoint("http://127.0.0.1:7777", 7777, NetworkTransportIds.WebSocket)).AsTask().GetAwaiter().GetResult());
            Assert.AreEqual(ENetworkErrorCode.InvalidEndpoint, badUrl.ErrorCode);
        }

        [Test]
        public void SendAsync_BeforeConnect_ThrowsNotConnected()
        {
            var transport = new WebSocketTransport();
            NetworkException error = Assert.Throws<NetworkException>(
                () => transport.SendAsync(new byte[] { 1 }).AsTask().GetAwaiter().GetResult());
            Assert.AreEqual(ENetworkErrorCode.NotConnected, error.ErrorCode);
        }

        [Test]
        public void CloseAsync_IsIdempotentAndNotifiesOnce()
        {
            var transport = new WebSocketTransport();
            int closedCount = 0;
            transport.Closed = (_, __) => closedCount++;

            Assert.DoesNotThrow(() => transport.CloseAsync().AsTask().GetAwaiter().GetResult());
            Assert.DoesNotThrow(() => transport.CloseAsync().AsTask().GetAwaiter().GetResult());
            Assert.AreEqual(ENetworkTransportState.Closed, transport.State);
            Assert.AreEqual(1, closedCount);
        }
    }
}
