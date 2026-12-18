using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Moirai.Atropos.Runtime
{
    /// <summary>
    /// UDP 传输实现：面向数据报，保留包边界，默认不提供可靠有序。
    /// </summary>
    /// <remarks>
    /// 每次 <see cref="SendAsync"/> 对应一个数据报；超过 <see cref="MaxDatagramBytes"/> 直接拒绝。 <br />
    /// 接收循环运行在后台任务，<see cref="DataReceived"/> 回调中的内存仅在回调期间有效，消费方必须立即复制。
    /// </remarks>
    public sealed class UdpTransport : ITransport
    {
        /// <summary>单数据报最大字节数（UDP 载荷上限 65507）。</summary>
        public const int MaxDatagramBytes = 65507;

        private const int ReceiveBufferSize = 65535;

        private readonly object _gate = new object();
        private UdpClient _client;
        private IPEndPoint _remote;
        private CancellationTokenSource _lifetimeCts;
        private int _state = (int)ENetworkTransportState.Created;
        private int _closeRequested;
        private int _closedNotified;

        /// <inheritdoc />
        public string TransportId => NetworkTransportIds.Udp;

        /// <inheritdoc />
        public ENetworkTransportState State => (ENetworkTransportState)Volatile.Read(ref _state);

        /// <inheritdoc />
        public TransportDataHandler DataReceived { get; set; }

        /// <inheritdoc />
        public TransportClosedHandler Closed { get; set; }

        /// <inheritdoc />
        public async ValueTask ConnectAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default)
        {
            if (!endpoint.IsValid)
            {
                throw new NetworkException(ENetworkErrorCode.InvalidEndpoint, "A valid endpoint is required.");
            }
            if (!string.Equals(endpoint.TransportId, NetworkTransportIds.Udp, StringComparison.Ordinal))
            {
                throw new NetworkException(ENetworkErrorCode.NotSupported, $"UdpTransport cannot connect transport '{endpoint.TransportId}'.");
            }
            if (State != ENetworkTransportState.Created)
            {
                throw new InvalidOperationException("UdpTransport can only connect once.");
            }

            Volatile.Write(ref _state, (int)ENetworkTransportState.Connecting);
            UdpClient client = null;
            try
            {
                IPAddress[] addresses = await Dns.GetHostAddressesAsync(endpoint.Host).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (addresses == null || addresses.Length == 0)
                {
                    throw new SocketException((int)SocketError.HostNotFound);
                }

                IPAddress target = addresses[0];
                for (int i = 0; i < addresses.Length; i++)
                {
                    if (addresses[i].AddressFamily == AddressFamily.InterNetwork)
                    {
                        target = addresses[i];
                        break;
                    }
                }

                client = new UdpClient(target.AddressFamily);
                client.Connect(target, endpoint.Port);
                cancellationToken.ThrowIfCancellationRequested();

                lock (_gate)
                {
                    _client = client;
                    _remote = new IPEndPoint(target, endpoint.Port);
                    _lifetimeCts = new CancellationTokenSource();
                }

                Volatile.Write(ref _state, (int)ENetworkTransportState.Connected);
                Task loop = Task.Run(() => ReceiveLoopAsync(client, _lifetimeCts.Token));
                _ = loop;
            }
            catch (OperationCanceledException)
            {
                client?.Close();
                Volatile.Write(ref _state, (int)ENetworkTransportState.Closed);
                throw;
            }
            catch (Exception exception)
            {
                client?.Close();
                if (cancellationToken.IsCancellationRequested)
                {
                    Volatile.Write(ref _state, (int)ENetworkTransportState.Closed);
                    throw new OperationCanceledException(cancellationToken);
                }

                Volatile.Write(ref _state, (int)ENetworkTransportState.Faulted);
                NotifyClosed(ENetworkErrorCode.ConnectFailed);
                throw new NetworkException(ENetworkErrorCode.ConnectFailed,
                    $"UDP connect to {endpoint.Host}:{endpoint.Port} failed.", exception);
            }
        }

        /// <inheritdoc />
        public async ValueTask SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
        {
            UdpClient client = _client;
            if (client == null || State != ENetworkTransportState.Connected)
            {
                throw new NetworkException(ENetworkErrorCode.NotConnected, "UDP transport is not connected.");
            }
            if (data.Length > MaxDatagramBytes)
            {
                throw new NetworkException(ENetworkErrorCode.PacketTooLarge,
                    $"UDP datagram exceeds {MaxDatagramBytes} bytes.");
            }

            try
            {
                await client.SendAsync(data.ToArray(), data.Length).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                Fail(ENetworkErrorCode.IoFailure, exception);
                throw new NetworkException(ENetworkErrorCode.IoFailure, "UDP send failed.", exception);
            }
        }

        /// <inheritdoc />
        public ValueTask CloseAsync(CancellationToken cancellationToken = default)
        {
            CloseCore(ENetworkErrorCode.Closed, notifyClosed: true);
            return default;
        }

        private async Task ReceiveLoopAsync(UdpClient client, CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    UdpReceiveResult result;
                    try
                    {
                        result = await client.ReceiveAsync().ConfigureAwait(false);
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                    catch (SocketException exception)
                    {
                        if (Volatile.Read(ref _closeRequested) == 0)
                        {
                            Fail(ENetworkErrorCode.IoFailure, exception);
                        }
                        break;
                    }
                    catch (Exception)
                    {
                        if (Volatile.Read(ref _closeRequested) == 0)
                        {
                            Fail(ENetworkErrorCode.IoFailure, null);
                        }
                        break;
                    }

                    if (result.Buffer == null || result.Buffer.Length == 0) continue;

                    try
                    {
                        DataReceived?.Invoke(this, new ReadOnlyMemory<byte>(result.Buffer, 0, result.Buffer.Length));
                    }
                    catch (Exception)
                    {
                        // 消费方异常不得终止传输接收循环；由消费方自身记录与隔离。
                    }
                }
            }
            finally
            {
                _ = client;
                _ = cancellationToken;
            }
        }

        private void Fail(ENetworkErrorCode errorCode, Exception exception)
        {
            _ = exception;
            CloseCore(errorCode, notifyClosed: true);
        }

        private void CloseCore(ENetworkErrorCode errorCode, bool notifyClosed)
        {
            bool first = Interlocked.Exchange(ref _closeRequested, 1) == 0;
            if (first)
            {
                Volatile.Write(ref _state, (int)ENetworkTransportState.Closing);
            }

            CancellationTokenSource lifetime;
            UdpClient client;
            lock (_gate)
            {
                lifetime = _lifetimeCts;
                _lifetimeCts = null;
                client = _client;
                _client = null;
                _remote = null;
            }

            try
            {
                lifetime?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
            lifetime?.Dispose();
            try
            {
                client?.Close();
            }
            catch (ObjectDisposedException)
            {
            }

            if (first)
            {
                Volatile.Write(ref _state,
                    errorCode == ENetworkErrorCode.Closed || errorCode == ENetworkErrorCode.None
                        ? (int)ENetworkTransportState.Closed
                        : (int)ENetworkTransportState.Faulted);
            }

            if (notifyClosed)
            {
                NotifyClosed(errorCode);
            }
        }

        private void NotifyClosed(ENetworkErrorCode errorCode)
        {
            if (Interlocked.Exchange(ref _closedNotified, 1) != 0) return;

            try
            {
                Closed?.Invoke(this, errorCode);
            }
            catch (Exception)
            {
                // 关闭回调异常不得逃逸到 IO 循环/调用线程。
            }
        }
    }
}
