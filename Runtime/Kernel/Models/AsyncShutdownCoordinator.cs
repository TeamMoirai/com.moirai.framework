using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos
{
    /// <summary>
    /// 异步关闭协作者：服务级取消令牌 + 在途操作登记 + 带预算的排空等待。
    /// </summary>
    /// <remarks>
    /// 通用机制件：持有 <see cref="CancellationTokenSource"/> 的服务用它把"停止接新 → 取令牌 → 排空在途"三段收进一个对象， <br />
    /// 服务本体只实现 <see cref="IAsyncShutdownService"/> 并转发到本协作者，超时后的同步兜底由服务自己负责。 <br />
    /// 线程口径：登记/计数经 Interlocked 维护，令牌取消线程安全；<see cref="WaitDrainAsync"/> 由关闭编排方（主线程）调用。
    /// </remarks>
    public sealed class AsyncShutdownCoordinator
    {
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private int _inFlight;
        private volatile bool _shutdownRequested;

        /// <summary>
        /// 请求关闭（幂等）：此后 <see cref="BeginOperation"/> 抛异常，令牌进入取消态。
        /// </summary>
        public void RequestShutdown()
        {
            if (_shutdownRequested)
            {
                return;
            }

            _shutdownRequested = true;
            _cts.Cancel();
        }

        /// <summary>
        /// 登记一个在途操作；已请求关闭时抛 <see cref="GameException"/>。
        /// </summary>
        /// <remarks>先计数后复查关闭标志：与 <see cref="RequestShutdown"/> 并发时，要么计数先落位（排空必可见），要么拒绝并回滚——不存在滑过拒绝又不被排空看见的在途操作。</remarks>
        /// <param name="operationName">操作名（异常消息用于定位拒绝来源）。</param>
        /// <returns>在途生命周期，Dispose 时在途数减一。</returns>
        public InFlightScope BeginOperation(string operationName)
        {
            Interlocked.Increment(ref _inFlight);
            if (Volatile.Read(ref _shutdownRequested))
            {
                Interlocked.Decrement(ref _inFlight);
                throw new GameException(StringUtility.Format(
                    "Operation '{0}' was rejected: the service is shutting down.", operationName));
            }

            return new InFlightScope(this);
        }

        /// <summary>
        /// 带预算等待在途排空。
        /// </summary>
        /// <param name="budget">排空预算。</param>
        /// <param name="cancellationToken">外部预算令牌：进入取消态即停止等待（宿主要求提前收口）。</param>
        /// <returns>预算内排空返回 <c>true</c>；预算耗尽或令牌取消返回 <c>false</c>。</returns>
        public async UniTask<bool> WaitDrainAsync(TimeSpan budget, CancellationToken cancellationToken)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            while (Volatile.Read(ref _inFlight) > 0)
            {
                if (stopwatch.Elapsed >= budget)
                {
                    return false;
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    return false;
                }

                await UniTask.Yield();
            }

            return true;
        }

        /// <summary>服务令牌（请求关闭即取消；读写管线应与外部令牌链接使用）。</summary>
        public CancellationToken Token => _cts.Token;

        /// <summary>是否已请求关闭。</summary>
        public bool IsShutdownRequested => _shutdownRequested;

        /// <summary>当前在途操作数（诊断用）。</summary>
        public int InFlightCount => Volatile.Read(ref _inFlight);

        /// <summary>
        /// 一个在途操作的生命周期（Dispose 时在途数减一）。
        /// </summary>
        public readonly struct InFlightScope : IDisposable
        {
            private readonly AsyncShutdownCoordinator _owner;

            internal InFlightScope(AsyncShutdownCoordinator owner)
            {
                _owner = owner;
            }

            /// <summary>
            /// 退出在途登记。
            /// </summary>
            public void Dispose()
            {
                _owner?.Release();
            }
        }

        private void Release()
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }
}
