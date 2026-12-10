using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 存档处理器云同步泵：待回传意图的后台在途泵——登记触发调度、合并窗并趟、失败指数退避、退出后重查自愈漏触发、关停收尾直通回传。
    /// </summary>
    /// <remarks>
    /// 泵经 <see cref="RunTrackedAsync"/> 登记在途并纳入关停排空，网络等待全部发生在工作线程，不阻塞任何调用方。 <br />
    /// 泵归处理器持有（不在后端内部自持后台任务），1 秒合并窗把「写主块 + 写元数据 + 删空档」等连续提交并成一趟； <br />
    /// 远端失败按指数退避重试，上限 60 秒——「联网后自动补传」是云同步的默认预期。 <br />
    /// 排程在关停后拒绝（关停收尾直通回传接管，余项留待下次启动补传）。
    /// </remarks>
    public abstract partial class SaveBackend
    {
        /// <summary>拉取对账关注的扩展名（存档容器与截图 sidecar；截图固定 <c>.screenshot.png</c>，存档扩展名经设置读取）。</summary>
        private static readonly string[] s_CloudSyncPullExtensions = { SaveScreenshotUtility.SCREENSHOT_FILE_SUFFIX };
        /// <summary>泵的合并窗（连续提交并成一趟；测试注入零值跳过等待）。</summary>
        [NonSerialized] internal TimeSpan CloudSyncMergeWindow = TimeSpan.FromSeconds(1);

        /// <summary>泵的失败退避起点（D4；测试注入零值跳过等待）。</summary>
        [NonSerialized] internal TimeSpan CloudSyncRetryBackoffInitial = TimeSpan.FromSeconds(1);

        /// <summary>泵的失败退避上限（60 秒）。</summary>
        [NonSerialized] internal static readonly TimeSpan CloudSyncRetryBackoffMax = TimeSpan.FromSeconds(60);

        /// <summary>泵在途/排队守卫（0 = 空闲，1 = 已排队或在途；Interlocked 通道，收尾回传接管同一槽位）。</summary>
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
        /// 关停收尾直通回传：有待同步变更时启动一次不带合并窗的回传，令牌只受单服务预算约束（不链服务令牌）。
        /// </summary>
        /// <remarks>
        /// 「存档后立刻退出」落在合并窗内的回传由这里补上，不必等下次启动。返回的取消源由 <see cref="OnShutdownAsync"/> 在预算耗尽时取消—— <br />
        /// 被取消的回传留下待同步记录，下次启动补传；镜像已提交，不丢档只延迟同步。 <br />
        /// 与常规泵共用槽位守卫：已排队/在途的泵会被随后的服务令牌取消收尾，其集合由本入口接管续传。
        /// </remarks>
        /// <returns>收尾回传的取消源（无待同步变更时为 <c>null</c>，调用方无需取消）。</returns>
        internal CancellationTokenSource StartCloudSyncFlush()
        {
            if (!StorageBackend.HasPendingSync)
            {
                return null;
            }

            var flushCts = new CancellationTokenSource();
            Interlocked.Exchange(ref _cloudSyncQueued, 1);
            AsyncShutdownCoordinator.InFlightScope inFlight = _shutdownCoordinator.BeginOperation("CloudSyncFlush");
            _ = RunTrackedCoreAsync(CancellationToken.None, inFlight, flushCts.Token, RunCloudSyncFlushAsync);
            return flushCts;
        }

        /// <summary>
        /// 常规泵主体：合并窗 → 排空循环；退出时复位守卫并重查待同步（登记晚于最后一次空查也不漏触发）。
        /// </summary>
        private async UniTask RunCloudSyncPumpAsync(CancellationToken linkedToken)
        {
            try
            {
                if (CloudSyncMergeWindow > TimeSpan.Zero)
                {
                    await UniTask.Delay(CloudSyncMergeWindow, DelayType.Realtime, cancellationToken: linkedToken, cancelImmediately: true).SuppressCancellationThrow();
                }

                await RunCloudSyncLoopAsync(linkedToken);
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

        /// <summary>
        /// 关停收尾回传主体：无合并窗的排空循环；预算耗尽由 <see cref="OnShutdownAsync"/> 取消，余项留待下次启动补传。
        /// </summary>
        private async UniTask RunCloudSyncFlushAsync(CancellationToken linkedToken)
        {
            try
            {
                await RunCloudSyncLoopAsync(linkedToken);
            }
            finally
            {
                Interlocked.Exchange(ref _cloudSyncQueued, 0);
            }
        }

        /// <summary>
        /// 云同步对账（D1 裁决：显式入口，宿主在启动或进入存档界面时 await）：推送待同步变更 → 按数据根全命名空间列远端键 → 持文件门逐档裁决拉取。
        /// </summary>
        /// <remarks>
        /// 推送先于拉取——本机删除的档不会被拉取复活（待删记录在远端确认前一直留在日志里）。 <br />
        /// 列键不限默认文件夹：云端键是数据根相对路径，拉取面与推送面对称。 <br />
        /// 每档持文件门调 <see cref="SaveStorageBackend.ReadAllBytesAsync"/>：等门的读方不会读到同步中途的档； <br />
        /// 远端失败在门内逐档降级（后端自身语义），不扩大取消面。
        /// </remarks>
        /// <param name="cancellationToken">调用方取消令牌（与服务令牌链接后交给管线）。</param>
        /// <returns>对账完成的异步任务。</returns>
        private async UniTask SynchronizeCoreAsync(CancellationToken cancellationToken)
        {
            // 设置实例经 Resources.Load 惰性装载，仅主线程可用：切线程池前物化一次，
            // 拉取过滤与路径解析在线程池上只做字段读，不再触发装载
            string saveFileExtension = SaveServiceSettings.SaveFileExtension;
            await RunCloudSyncLoopAsync(cancellationToken);
            CloudSaveKvStore remote = (StorageBackend as CloudSaveStorageBackend)?.RemoteStore;
            if (remote == null)
            {
                return;
            }

            CloudKvEntryInfo[] entries;
            try
            {
                // 空前缀 = 数据根全命名空间：云端键为数据根相对路径，自定义文件夹（如 Slots/）的档推得上也要拉得回，与推送对称
                entries = await remote.EnumerateAsync(string.Empty, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                LogUtility.Warning("[SaveService] Cloud sync pull skipped (remote listing failed), exception: {0}.", exception.GetType().Name);
                return;
            }

            for (int i = 0; i < entries.Length; i++)
            {
                string key = entries[i].Key;
                if (string.IsNullOrEmpty(key))
                {
                    continue;
                }

                if (!IsPullTargetExtension(key, saveFileExtension))
                {
                    continue;
                }

                // 键 → SavePaths（经路径解析器校验；不合规键跳过不阻断整趟对账）
                SavePaths paths;
                try
                {
                    paths = ResolveSavePaths(fileNameOf(key), folderNameOf(key));
                }
                catch (Exception exception)
                {
                    LogUtility.Warning("[SaveService] Cloud sync pull skips invalid remote key, key: {0}, exception: {1}.", key, exception.GetType().Name);
                    continue;
                }

                GateScope scope = GateScope.EnterFile(paths);
                await scope.WaitAsync(cancellationToken);
                try
                {
                    await StorageBackend.ReadAllBytesAsync(paths.SaveFilePath, cancellationToken);
                }
                finally
                {
                    scope.Leave();
                }
            }
        }

        /// <summary>
        /// 键是否为拉取目标扩展名（存档容器 / 截图 sidecar；其余键不参与对账；扩展名取主线程物化的快照）。
        /// </summary>
        private static bool IsPullTargetExtension(string key, string saveFileExtension)
        {
            if (key.EndsWith(saveFileExtension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            for (int i = 0; i < s_CloudSyncPullExtensions.Length; i++)
            {
                if (key.EndsWith(s_CloudSyncPullExtensions[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 云端键切出文件夹名（首段；无文件夹段回退默认）。
        /// </summary>
        private static string folderNameOf(string cloudKey)
        {
            int slash = cloudKey.IndexOf('/');
            return slash > 0 ? cloudKey.Substring(0, slash) : SaveServiceDefaults.DEFAULT_FOLDER_NAME;
        }

        /// <summary>
        /// 云端键切出文件名（末段）。
        /// </summary>
        private static string fileNameOf(string cloudKey)
        {
            int slash = cloudKey.LastIndexOf('/');
            return slash >= 0 ? cloudKey.Substring(slash + 1) : cloudKey;
        }

        /// <summary>
        /// 云同步对账能力实现（门面经 <see cref="ISaveBackendCloudSyncCapability"/> 协商取用）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        UniTask ISaveBackendCloudSyncCapability.SynchronizeAsync(CancellationToken cancellationToken)
        {
            return RunTrackedAsync("CloudSyncPull", cancellationToken, SynchronizeCoreAsync);
        }

        /// <summary>
        /// 云同步排空循环：切线程池后反复回放待同步变更，远端仍不可达时按指数退避重试（上限 60 秒），取消即止。
        /// </summary>
        /// <remarks>退避等待响应取消（<c>SuppressCancellationThrow</c> 不抛——取消后循环条件复核退出，余项留在集合与日志内）。</remarks>
        private async UniTask RunCloudSyncLoopAsync(CancellationToken token)
        {
            await UniTask.SwitchToThreadPool();
            TimeSpan backoff = CloudSyncRetryBackoffInitial;
            while (!token.IsCancellationRequested && StorageBackend.HasPendingSync)
            {
                await StorageBackend.SynchronizeAsync(token);
                if (!StorageBackend.HasPendingSync)
                {
                    break;
                }

                if (backoff > TimeSpan.Zero)
                {
                    await UniTask.Delay(backoff, DelayType.Realtime, cancellationToken: token, cancelImmediately: true).SuppressCancellationThrow();
                }

                backoff = TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, CloudSyncRetryBackoffMax.Ticks));
            }
        }
    }
}
