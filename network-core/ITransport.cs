using System;
using System.Threading;
using System.Threading.Tasks;

namespace Moirai.Atropos.Runtime
{
    /// <summary>数据到达回调：内存仅在回调期间有效，消费方必须立即复制。</summary>
    /// <param name="transport">数据来源的传输。</param>
    /// <param name="data">收到的数据。</param>
    public delegate void TransportDataHandler(ITransport transport, ReadOnlyMemory<byte> data);

    /// <summary>传输关闭回调：正常关闭与故障都会触发（每条传输至多一次）。</summary>
    /// <param name="transport">关闭的传输。</param>
    /// <param name="errorCode">关闭原因码。</param>
    public delegate void TransportClosedHandler(ITransport transport, ENetworkErrorCode errorCode);

    /// <summary>
    /// 传输抽象：面向数据的可靠/不可靠连接由具体实现承载，消费方只按本接口收发。
    /// </summary>
    public interface ITransport
    {
        /// <summary>传输类型标识（<see cref="NetworkTransportIds"/>）。</summary>
        string TransportId { get; }

        /// <summary>当前生命周期状态。</summary>
        ENetworkTransportState State { get; }

        /// <summary>数据到达回调。</summary>
        TransportDataHandler DataReceived { get; set; }

        /// <summary>关闭回调。</summary>
        TransportClosedHandler Closed { get; set; }

        /// <summary>
        /// 连接端点。只能成功调用一次；重复调用或状态非 <see cref="ENetworkTransportState.Created"/> 时抛异常。
        /// </summary>
        /// <param name="endpoint">目标端点。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        ValueTask ConnectAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default);

        /// <summary>
        /// 发送数据。未连接时抛 <see cref="ENetworkErrorCode.NotConnected"/>。
        /// </summary>
        /// <param name="data">待发数据。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        ValueTask SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);

        /// <summary>
        /// 关闭传输。幂等：重复调用无副作用；关闭回调至多触发一次。
        /// </summary>
        /// <param name="cancellationToken">取消令牌。</param>
        ValueTask CloseAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>传输工厂抽象：按传输类型标识创建 <see cref="ITransport"/>。</summary>
    public interface ITransportFactory
    {
        /// <summary>本工厂创建的传输类型标识。</summary>
        string TransportId { get; }

        /// <summary>创建一个新传输实例。</summary>
        ITransport Create();
    }
}
