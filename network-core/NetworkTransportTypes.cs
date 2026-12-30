using System;

namespace Moirai.Atropos.Runtime
{
    /// <summary>内置传输类型标识常量。</summary>
    public static class NetworkTransportIds
    {
        /// <summary>TCP 传输（预留标识）。</summary>
        public const string Tcp = "tcp";

        /// <summary>UDP 传输。</summary>
        public const string Udp = "udp";

        /// <summary>WebSocket 传输。</summary>
        public const string WebSocket = "websocket";
    }

    /// <summary>传输生命周期状态：单向推进，故障不回退。</summary>
    public enum ENetworkTransportState : byte
    {
        /// <summary>已创建，尚未连接。</summary>
        Created = 0,

        /// <summary>连接中。</summary>
        Connecting = 1,

        /// <summary>已连接，可收发。</summary>
        Connected = 2,

        /// <summary>主动关闭中。</summary>
        Closing = 3,

        /// <summary>已关闭（终态）。</summary>
        Closed = 4,

        /// <summary>故障（终态）。</summary>
        Faulted = 5,
    }

    /// <summary>网络错误码：随 <see cref="NetworkException"/> 与关闭回调携带。</summary>
    public enum ENetworkErrorCode : byte
    {
        /// <summary>无错误。</summary>
        None = 0,

        /// <summary>端点无效。</summary>
        InvalidEndpoint = 1,

        /// <summary>传输类型不支持该操作。</summary>
        NotSupported = 2,

        /// <summary>尚未连接。</summary>
        NotConnected = 3,

        /// <summary>载荷超出上限。</summary>
        PacketTooLarge = 4,

        /// <summary>连接失败。</summary>
        ConnectFailed = 5,

        /// <summary>IO 失败。</summary>
        IoFailure = 6,

        /// <summary>正常关闭。</summary>
        Closed = 7,

        /// <summary>远端主动断开。</summary>
        RemoteClosed = 8,

        /// <summary>连接超时。</summary>
        Timeout = 9,
    }

    /// <summary>网络端点：主机地址 + 端口 + 传输类型。</summary>
    [Serializable]
    public struct NetworkEndpoint
    {
        /// <summary>主机名或 IP / ws:// URL（按传输语义解释）。</summary>
        public string Host;

        /// <summary>端口；ws URL 自带端口时可为此前值。</summary>
        public ushort Port;

        /// <summary>期望的传输类型标识（<see cref="NetworkTransportIds"/>）。</summary>
        public string TransportId;

        /// <summary>构造端点。</summary>
        public NetworkEndpoint(string host, ushort port, string transportId)
        {
            Host = host;
            Port = port;
            TransportId = transportId;
        }

        /// <summary>端点是否有效：主机非空且传输类型已指定。</summary>
        public bool IsValid => !string.IsNullOrEmpty(Host) && !string.IsNullOrEmpty(TransportId);
    }

    /// <summary>网络异常：携带 <see cref="ENetworkErrorCode"/>。</summary>
    [Serializable]
    public class NetworkException : Exception
    {
        /// <summary>错误码。</summary>
        public ENetworkErrorCode ErrorCode { get; }

        /// <summary>按错误码构造。</summary>
        public NetworkException(ENetworkErrorCode errorCode, string message) : base(message)
        {
            ErrorCode = errorCode;
        }

        /// <summary>按错误码 + 内部异常构造。</summary>
        public NetworkException(ENetworkErrorCode errorCode, string message, Exception inner) : base(message, inner)
        {
            ErrorCode = errorCode;
        }
    }
}
