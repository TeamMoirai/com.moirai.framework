using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 存档处理器云同步泵：待回传意图的后台在途泵——登记触发调度、合并窗并趟、失败指数退避、退出后重查自愈漏触发。
    /// </summary>
    /// <remarks>
    /// 泵经 <see cref="RunTrackedAsync"/> 登记在途并纳入关停排空（W4.5 守卫），网络等待全部发生在工作线程，不阻塞任何调用方。 <br />
    /// D3 裁决：泵归处理器持有（不在后端内部自持后台任务），1 秒合并窗把「写主块 + 写元数据 + 删空档」等连续提交并成一趟； <br />
    /// D4 裁决：远端失败按指数退避重试，上限 60 秒——「联网后自动补传」是云同步的默认预期。 <br />
    /// 排程在关停后拒绝（关停收尾直通回传接管，余项留待下次启动补传）。
    /// </remarks>
    public abstract partial class SaveServiceHandler
    {
        /// <summary>泵的合并窗（连续提交并成一趟；测试注入零值跳过等待）。</summary>
        [NonSerialized] internal TimeSpan CloudSyncMergeWindow = TimeSpan.FromSeconds(1);

        /// <summary>泵的失败退避起点（D4；测试注入零值跳过等待）。</summary>
        [NonSerialized] internal TimeSpan CloudSyncRetryBackoffInitial = TimeSpan.FromSeconds(1);

        /// <summary>泵的失败退避上限（D4 裁决：60 秒）。</summary>
        [NonSerialized] internal static readonly TimeSpan CloudSyncRetryBackoffMax = TimeSpan.FromSeconds(60);

        /// <summary>泵在途/排队守卫（0 = 空闲，1 = 已排队或在途；Interlocked 通道）。</summary>
        private int _cloudSyncQueued;

        /// <summary>
        /// 调度一次云同步泵（待同步回调与启动补传共用；已排队或在途时合并为一次）。
        /// </summary>
        internal void ScheduleCloudSync()
        {
            if (_shutdownCoordinator.IsShutdownRequested)
            {
                return;
            }

            if (Interlocked.Exchange(ref _cloudSyncQueued, 1) == 1)
            {
                return;
            }

            _ = RunTrackedAsync("CloudSync", CancellationToken.None, RunCloudSyncPumpAsync);
        }

        /// <summary>
        /// 泵主体：合并窗 → 切线程池 → 排空循环（远端仍不可达时按指数退避重试）。
        /// </summary>
        /// <remarks>
        /// 合并窗与退避等待均响应服务取消（<c>SuppressCancellationThrow</c> 不抛——取消后直接进入收尾）。 <br />
        /// 退出时守卫复位并重查待同步：登记发生在最后一次空查之后也不会漏触发。
        /// </remarks>
        private async UniTask RunCloudSyncPumpAsync(CancellationToken linkedToken)
        {
            try
            {
                if (CloudSyncMergeWindow > TimeSpan.Zero)
                {
                    await UniTask.Delay(CloudSyncMergeWindow, cancellationToken: linkedToken, cancelImmediately: true).SuppressCancellationThrow();
                }

                await UniTask.SwitchToThreadPool();
                TimeSpan backoff = CloudSyncRetryBackoffInitial;
                while (!linkedToken.IsCancellationRequested && StorageBackend.HasPendingSync)
                {
                    await StorageBackend.SynchronizeAsync(linkedToken);
                    if (!StorageBackend.HasPendingSync)
                    {
                        break;
                    }

                    if (backoff > TimeSpan.Zero)
                    {
                        await UniTask.Delay(backoff, cancellationToken: linkedToken, cancelImmediately: true).SuppressCancellationThrow();
                    }

                    backoff = TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, CloudSyncRetryBackoffMax.Ticks));
                }
            }
            finally
            {
                Interlocked.Exchange(ref _cloudSyncQueued, 0);
                if (!_shutdownCoordinator.IsShutdownRequested && StorageBackend.HasPendingSync)
                {
                    ScheduleCloudSync();
                }
            }
        }
    }
}
