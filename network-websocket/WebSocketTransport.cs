using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Moirai.Atropos.Runtime
{
    /// <summary>
    /// WebSocket 传输实现：面向消息，默认二进制帧承载数据包载荷。
    /// </summary>
    /// <remarks>
    /// 端点 <see cref="NetworkEndpoint.Host"/> 为完整 WebSocket URL（ws:// 或 wss://）， <see cref="NetworkEndpoint.Port"/> 仅作端点校验占位。 <br />
    /// 接收循环运行在后台任务，<see cref="DataReceived"/> 回调中的内存仅在回调期间有效，消费方必须立即复制。
    /// </remarks>
    public sealed class WebSocketTransport : ITransport
    {
        private const int ReceiveBufferSize = 8192;
        private const int MaxMessageBytes = 64 * 1024;

        private readonly object _gate = new object();
        private ClientWebSocket _socket;
        private CancellationTokenSource _lifetimeCts;
        private int _state = (int)ENetworkTransportState.Created;
        private int _closeRequested;
        private int _closedNotified;

        /// <inheritdoc />
        public string TransportId => NetworkTransportIds.WebSocket;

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
            if (!string.Equals(endpoint.TransportId, NetworkTransportIds.WebSocket, StringComparison.Ordinal))
            {
                throw new NetworkException(ENetworkErrorCode.NotSupported,
                    $"WebSocketTransport cannot connect transport '{endpoint.TransportId}'.");
            }
            if (State != ENetworkTransportState.Created)
            {
                throw new InvalidOperationException("WebSocketTransport can only connect once.");
            }

            if (!TryBuildUri(endpoint.Host, out Uri uri))
            {
                throw new NetworkException(ENetworkErrorCode.InvalidEndpoint,
                    $"WebSocket endpoint host must be a ws:// or wss:// URL: '{endpoint.Host}'.");
            }

            Volatile.Write(ref _state, (int)ENetworkTransportState.Connecting);
            var socket = new ClientWebSocket();
            try
            {
                await socket.ConnectAsync(uri, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();

                lock (_gate)
                {
                    _socket = socket;
                    _lifetimeCts = new CancellationTokenSource();
                }

                Volatile.Write(ref _state, (int)ENetworkTransportState.Connected);
                Task loop = Task.Run(() => ReceiveLoopAsync(socket, _lifetimeCts.Token));
                _ = loop;
            }
            catch (OperationCanceledException)
            {
                socket.Dispose();
                Volatile.Write(ref _state, (int)ENetworkTransportState.Closed);
                throw;
            }
            catch (PlatformNotSupportedException exception)
            {
                socket.Dispose();
                Volatile.Write(ref _state, (int)ENetworkTransportState.Faulted);
                NotifyClosed(ENetworkErrorCode.NotSupported);
                throw new NetworkException(ENetworkErrorCode.NotSupported,
                    "WebSocket transport is not supported on this platform.", exception);
            }
            catch (Exception exception)
            {
                socket.Dispose();
                if (cancellationToken.IsCancellationRequested)
                {
                    Volatile.Write(ref _state, (int)ENetworkTransportState.Closed);
                    throw new OperationCanceledException(cancellationToken);
                }

                Volatile.Write(ref _state, (int)ENetworkTransportState.Faulted);
                NotifyClosed(ENetworkErrorCode.ConnectFailed);
                throw new NetworkException(ENetworkErrorCode.ConnectFailed,
                    $"WebSocket connect to '{uri}' failed.", exception);
            }
        }

        /// <inheritdoc />
        public async ValueTask SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
        {
            ClientWebSocket socket = _socket;
            if (socket == null || State != ENetworkTransportState.Connected)
            {
                throw new NetworkException(ENetworkErrorCode.NotConnected, "WebSocket transport is not connected.");
            }
            if (data.Length > MaxMessageBytes)
            {
                throw new NetworkException(ENetworkErrorCode.PacketTooLarge,
                    $"WebSocket message exceeds {MaxMessageBytes} bytes.");
            }

            try
            {
                await socket.SendAsync(data, WebSocketMessageType.Binary, endOfMessage: true, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                Fail(ENetworkErrorCode.IoFailure, exception);
                throw new NetworkException(ENetworkErrorCode.IoFailure, "WebSocket send failed.", exception);
            }
        }

        /// <inheritdoc />
        public async ValueTask CloseAsync(CancellationToken cancellationToken = default)
        {
            ClientWebSocket socket = _socket;
            if (socket != null && socket.State == WebSocketState.Open)
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "closing", timeout.Token).ConfigureAwait(false);
                }
                catch (Exception)
                {
                }
            }

            CloseCore(ENetworkErrorCode.Closed, notifyClosed: true);
        }

        private static bool TryBuildUri(string host, out Uri uri)
        {
            uri = null;
            if (string.IsNullOrWhiteSpace(host)) return false;
            if (!Uri.TryCreate(host, UriKind.Absolute, out Uri parsed)) return false;
            if (!string.Equals(parsed.Scheme, "ws", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(parsed.Scheme, "wss", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            uri = parsed;
            return true;
        }

        private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
        {
            byte[] buffer = new byte[ReceiveBufferSize];
            using var message = new MemoryStream(256);
            try
            {
                while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
                {
                    WebSocketReceiveResult result;
                    try
                    {
                        result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                    catch (Exception exception)
                    {
                        if (Volatile.Read(ref _closeRequested) == 0)
                        {
                            Fail(ENetworkErrorCode.IoFailure, exception);
                        }
                        break;
                    }

                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        CloseCore(ENetworkErrorCode.Closed, notifyClosed: true);
                        break;
                    }

                    if (result.MessageType == WebSocketMessageType.Text) continue;

                    if (message.Length + result.Count > MaxMessageBytes)
                    {
                        message.SetLength(0);
                        Fail(ENetworkErrorCode.PacketTooLarge, null);
                        break;
                    }

                    message.Write(buffer, 0, result.Count);
                    if (!result.EndOfMessage) continue;

                    byte[] payload = message.ToArray();
                    message.SetLength(0);
                    if (payload.Length == 0) continue;

                    try
                    {
                        DataReceived?.Invoke(this, new ReadOnlyMemory<byte>(payload, 0, payload.Length));
                    }
                    catch (Exception)
                    {
                        // 消费方异常不得终止传输接收循环；由消费方自身记录与隔离。
                    }
                }
            }
            finally
            {
                _ = socket;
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
            ClientWebSocket socket;
            lock (_gate)
            {
                lifetime = _lifetimeCts;
                _lifetimeCts = null;
                socket = _socket;
                _socket = null;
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
                socket?.Dispose();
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
