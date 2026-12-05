using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos
{
    /// <summary>
    /// 异步关闭协作者：服务级取消令牌 + 在途操作登记 + 带预算的排空等待。
    /// </summary>
    /// <remarks>
    /// 方案 W4 的通用机制件：持有 <see cref="CancellationTokenSource"/> 的服务用它把"停止接新 → 取令牌 → 排空在途"三段收进一个对象， <br />
    /// 服务本体只实现 <see cref="IAsyncShutdownService"/> 并转发到本协作者，超时后的同步兜底由服务自己负责。 <br />
    /// 线程口径：登记/计数经 Interlocked 维护，令牌取消线程安全；<see cref="WaitDrainAsync"/> 由关闭编排方（主线程）调用。
    /// </remarks>
    public sealed class AsyncShutdownCoordinator
    {
        private readonly CancellationTokenSource s_Cts = new CancellationTokenSource();
        private int s_InFlight;
        private volatile bool s_ShutdownRequested;

        /// <summary>请求关闭（幂等）：此后 <see cref="BeginOperation"/> 抛异常，令牌进入取消态。</summary>
        public void RequestShutdown()
        {
            if (s_ShutdownRequested)
            {
                return;
            }

            s_ShutdownRequested = true;
            s_Cts.Cancel();
        }

        /// <summary>登记一个在途操作；已请求关闭时抛 <see cref="GameException"/>。</summary>
        /// <param name="operationName">操作名（异常消息用于定位拒绝来源）。</param>
        /// <returns>在途生命周期，Dispose 时在途数减一。</returns>
        public InFlightScope BeginOperation(string operationName)
        {
            if (s_ShutdownRequested)
            {
                throw new GameException(StringUtility.Format(
                    "Operation '{0}' was rejected: the service is shutting down.", operationName));
            }

            Interlocked.Increment(ref s_InFlight);
            return new InFlightScope(this);
        }

        /// <summary>带预算等待在途排空。</summary>
        /// <param name="budget">排空预算；耗尽返回 <c>false</c>（调用方记 Fatal 后走同步兜底）。</param>
        /// <returns>预算内排空返回 <c>true</c>。</returns>
        public async UniTask<bool> WaitDrainAsync(TimeSpan budget)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            while (Volatile.Read(ref s_InFlight) > 0)
            {
                if (stopwatch.Elapsed >= budget)
                {
                    return false;
                }

                await UniTask.Yield();
            }

            return true;
        }

        /// <summary>服务令牌（请求关闭即取消；读写管线应与外部令牌链接使用）。</summary>
        public CancellationToken Token => s_Cts.Token;

        /// <summary>是否已请求关闭。</summary>
        public bool IsShutdownRequested => s_ShutdownRequested;

        /// <summary>当前在途操作数（诊断用）。</summary>
        public int InFlightCount => Volatile.Read(ref s_InFlight);

        /// <summary>一个在途操作的生命周期（Dispose 时在途数减一）。</summary>
        public readonly struct InFlightScope : IDisposable
        {
            private readonly AsyncShutdownCoordinator _owner;

            internal InFlightScope(AsyncShutdownCoordinator owner)
            {
                _owner = owner;
            }

            /// <summary>退出在途登记。</summary>
            public void Dispose()
            {
                _owner?.Release();
            }
        }

        private void Release()
        {
            Interlocked.Decrement(ref s_InFlight);
        }
    }
}
