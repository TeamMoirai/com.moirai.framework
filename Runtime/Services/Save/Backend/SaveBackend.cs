using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Debugger;
using UnityEngine;
using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 存档处理器抽象基类：承载格式与编排管线（路径解析与参数校验、多块容器组装与解析、版本化文件头读写与 CRC、载荷变换钩子、按路径串行门、槽位与块枚举），持久化 IO 委托存储层。
    /// </summary>
    /// <remarks>
    /// 序列化后端（<see cref="ISaveSerializer"/>）、存储后端（<see cref="ISaveStorage"/>）与存储管线三轴正交可插拔；文件 IO 在工作线程执行， <br />
    /// 大存档不阻塞主线程（<see cref="CancellationToken"/> 协作式取消贯穿读写）。 <br />
    /// 错误语义：写入失败 fail-fast 抛 <see cref="GameException"/>（不容忍半档状态）； <br />
    /// 读取失败返回 <c>default</c> 并记错误日志（错误判别用 Try* 族的 <see cref="SaveResult{T}"/>）；删除幂等——目标不存在视为成功。 <br />
    /// 实例由 <see cref="SaveServiceSettings"/> 序列化持有，经 <see cref="SaveService"/> 静态外观访问。
    /// </remarks>
    [Serializable]
    [MovedFrom(true, "Moirai.Atropos.Save", "Moirai.Atropos", "SaveServiceHandler")]
    public abstract partial class SaveBackend : ServiceBase, ISaveService, ISaveBackend, ISaveBackendScreenshotCapability, ISaveBackendSyncBlockWriteCapability, ISaveBackendEntityRestoreCapability, ISaveBackendCloudSyncCapability, IAsyncShutdownService, IServiceDebuggerPanels
    {
        /// <summary>存档数据根目录名（persistentDataPath 下）。源自 <see cref="SaveServiceDefaults"/>（中立宿主）。</summary>
        public const string DATA_FOLDER_NAME = SaveServiceDefaults.DATA_FOLDER_NAME;

        /// <summary>默认存档文件夹名。源自 <see cref="SaveServiceDefaults"/>（中立宿主）。</summary>
        public const string DEFAULT_FOLDER_NAME = SaveServiceDefaults.DEFAULT_FOLDER_NAME;

        /// <summary>便捷单对象 API（Save/Load/TryLoad）映射的保留数据块。源自 <see cref="SaveServiceDefaults"/>（中立宿主）。</summary>
        public const string MAIN_BLOCK_KEY = SaveServiceDefaults.MAIN_BLOCK_KEY;

        /// <summary>保留块键：槽位元数据块（JSON 后端）。源自 <see cref="SaveServiceDefaults"/>（中立宿主）。</summary>
        internal const string META_BLOCK_KEY = SaveServiceDefaults.META_BLOCK_KEY;

        /// <summary>保留块键前缀（用户块键禁止使用，避免与框架保留块冲突）。源自 <see cref="SaveServiceDefaults"/>（中立宿主）。</summary>
        internal const string RESERVED_BLOCK_KEY_PREFIX = SaveServiceDefaults.RESERVED_BLOCK_KEY_PREFIX;

        /// <summary>块键最大字符数。源自 <see cref="SaveServiceDefaults"/>（中立宿主）。</summary>
        internal const int MAX_BLOCK_KEY_LENGTH = SaveServiceDefaults.MAX_BLOCK_KEY_LENGTH;

        /// <summary>存档根路径覆盖点（仅供测试注入；非 null 时优先于 persistentDataPath）。转发 <see cref="SavePathResolver.s_OverrideBasePath"/>。</summary>
        internal static string s_OverrideBasePath
        {
            get => SavePathResolver.s_OverrideBasePath;
            set => SavePathResolver.s_OverrideBasePath = value;
        }

        [Tooltip("存储后端：存档 IO 的下沉目标（默认本地文件；云存档等自定义后端继承 SaveStorageBackend 接入）。置空时回退本地文件后端。")]
        [ProviderDropdown]
        [SerializeReference] private SaveStorageBackend m_StorageBackend = new FileSaveStorageBackend();

        [Tooltip("压缩提供方：容器字节在加密前压缩（空 = 不压缩）。写出档的文件头记录提供方 ID；自定义提供方须注册到 SaveCompressionRegistry 才能读回旧档。")]
        [ProviderDropdown]
        [SerializeReference] private CompressionStrategy m_CompressionProvider;

        [Tooltip("迁移回写：加载触发版本迁移成功后将迁移结果惰性回写存档（默认开）。关闭时迁移仅作用于当次加载的内存数据，同文件同会话不重复迁移（经会话级缓存），但存档文件保持旧版本。")]
        [SerializeField] private bool m_MigrationWriteBack = true;

        /// <summary>异步关闭协作者：服务级取消令牌与在途跟踪的事实源。</summary>
        /// <remarks>随 <see cref="OnInit"/> 的复活轮换：已关闭实例重新装配时换新实例，滞留的旧在途操作只计入旧协作者。</remarks>
        private AsyncShutdownCoordinator _shutdownCoordinator = new AsyncShutdownCoordinator();

        /// <summary>关闭协作者（partial 管线入口登记在途用；测试接缝由此取令牌）。</summary>
        internal AsyncShutdownCoordinator ShutdownCoordinatorForTests => _shutdownCoordinator;

        /// <summary>
        /// 驱动 <see cref="OnInit"/>（测试接缝：容器编排外直接装配，验证云同步挂接与启动补传）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void InitializeForTests() => OnInit();

        #region 关闭协调 [ASYNC SHUTDOWN]

        /// <summary>
        /// 登记在途并链接服务令牌后执行异步管线——处理器全部异步入口的统一收口。
        /// </summary>
        /// <remarks>
        /// 入口刻意保持非 async：关闭后的登记拒绝须同步抛出（fail-fast）——UniTask async 方法的同步段异常会被 builder 吃进任务而不传播。 <br />
        /// <paramref name="operation"/> 在调用线程同步启动：路径解析等主线程专属前置必须写在它的同步段内。
        /// </remarks>
        /// <param name="operationName">操作名（拒绝异常的定位用）。</param>
        /// <param name="cancellationToken">调用方取消令牌（与服务令牌链接后交给管线）。</param>
        /// <param name="operation">异步管线（入参为链接后的令牌）。</param>
        /// <returns>管线任务；退出时在途登记与链接令牌源一并释放。</returns>
        private UniTask RunTrackedAsync(string operationName, CancellationToken cancellationToken, Func<CancellationToken, UniTask> operation)
        {
            AsyncShutdownCoordinator.InFlightScope inFlight = _shutdownCoordinator.BeginOperation(operationName);
            return RunTrackedCoreAsync(_shutdownCoordinator.Token, inFlight, cancellationToken, operation);
        }

        /// <summary>
        /// 带返回值的在途管线收口，语义同无返回值重载。
        /// </summary>
        private UniTask<T> RunTrackedAsync<T>(string operationName, CancellationToken cancellationToken, Func<CancellationToken, UniTask<T>> operation)
        {
            AsyncShutdownCoordinator.InFlightScope inFlight = _shutdownCoordinator.BeginOperation(operationName);
            return RunTrackedCoreAsync(_shutdownCoordinator.Token, inFlight, cancellationToken, operation);
        }

        /// <summary>
        /// 在途管线的唯一退出路径：链接令牌随管线创建与弃置，在途登记在管线结束（完成/失败/取消）后释放。
        /// </summary>
        private static async UniTask RunTrackedCoreAsync(CancellationToken serviceToken, AsyncShutdownCoordinator.InFlightScope inFlight,
            CancellationToken cancellationToken, Func<CancellationToken, UniTask> operation)
        {
            CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, serviceToken);
            try
            {
                await operation(linked.Token);
            }
            finally
            {
                inFlight.Dispose();
                linked.Dispose();
            }
        }

        /// <summary>
        /// 带返回值的在途管线退出路径，语义同无返回值重载。
        /// </summary>
        private static async UniTask<T> RunTrackedCoreAsync<T>(CancellationToken serviceToken, AsyncShutdownCoordinator.InFlightScope inFlight,
            CancellationToken cancellationToken, Func<CancellationToken, UniTask<T>> operation)
        {
            CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, serviceToken);
            try
            {
                return await operation(linked.Token);
            }
            finally
            {
                inFlight.Dispose();
                linked.Dispose();
            }
        }

        /// <summary>
        /// 切到线程池执行写路径的工作线程段：服务令牌已取消则不启动；执行后不复核令牌——过了提交点并完成的工作如实回报结果。
        /// </summary>
        /// <remarks>
        /// 读路径仍走 <c>UniTask.RunOnThreadPool</c>（收尾复核令牌）：关闭中读回的数据不交给调用方。 <br />
        /// 续体落在线程池，串行门的 <c>Leave</c> 不得假设主线程。
        /// </remarks>
        private static async UniTask RunWriteOnThreadPool(Action action, CancellationToken linkedToken)
        {
            await UniTask.SwitchToThreadPool();
            linkedToken.ThrowIfCancellationRequested();
            action();
        }

        /// <summary>
        /// 带返回值的写路径线程池段，语义同无返回值重载。
        /// </summary>
        private static async UniTask<T> RunWriteOnThreadPool<T>(Func<T> func, CancellationToken linkedToken)
        {
            await UniTask.SwitchToThreadPool();
            linkedToken.ThrowIfCancellationRequested();
            return func();
        }

        #endregion 关闭协调 [ASYNC SHUTDOWN]

        /// <summary>存储后端（未配置时回退共享文件后端）；设值入口供测试与代码装配注入。</summary>
        /// <remarks>
        /// 严禁在核心管线惰性触达 <see cref="SaveServiceSettings"/>（<c>Resources.Load</c> 仅限主线程，工作线程触达即崩）。
        /// </remarks>
        internal SaveStorageBackend StorageBackend
        {
            get => m_StorageBackend ?? FileSaveStorageBackend.s_Default;
            set => m_StorageBackend = value;
        }

        #region 能力契约实现 [ISaveBackend]

        // 显式接口实现转发既有 internal 成员（签名携带 internal 类型，隐式实现触发 CS0051 并外扩公开面）；
        // 门面经 is ISaveBackend 能力协商取用，家族基座谱系随之降级为实现路径而非语义要求。

        SaveStorageBackend ISaveBackend.StorageBackend => StorageBackend;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        UniTask ISaveBackend.UpsertRawBlocksAsync(SavePaths paths, List<SaveBlockEntry> additions, CancellationToken cancellationToken)
            => UpsertRawBlocksAsync(paths, additions, cancellationToken);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        UniTask<Dictionary<string, byte[]>> ISaveBackend.ReadRawBlocksAsync(SavePaths paths, CancellationToken cancellationToken)
            => ReadRawBlocksAsync(paths, cancellationToken);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        UniTask ISaveBackend.MergeRawBlocksAsync(SavePaths paths, List<SaveBlockEntry> additions, List<string> removals, Func<Dictionary<string, byte[]>, List<string>> removalResolver, CancellationToken cancellationToken)
            => MergeRawBlocksAsync(paths, additions, removals, removalResolver, cancellationToken);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool ISaveBackend.TryGetSaveWriteTimeUtc(SavePaths paths, out DateTime writeTimeUtc)
            => TryGetSaveWriteTimeUtc(paths, out writeTimeUtc);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        UniTask ISaveBackendScreenshotCapability.WriteScreenshotAsync(SavePaths paths, byte[] pngBytes, CancellationToken cancellationToken)
            => WriteScreenshotAsync(paths, pngBytes, cancellationToken);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void ISaveBackendSyncBlockWriteCapability.SaveBlock<T>(T data, string fileName, string key, string folderName, ushort backend, int dataVersion)
            => SaveBlock(data, fileName, key, folderName, backend, dataVersion);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [SuppressMessage("Performance", "MA6001", Justification = "存档 I/O 冷路径，闭包按操作一次分配；随 Save 重构改委托形态")]
        UniTask ISaveBackendEntityRestoreCapability.RestoreEntitiesTrackedAsync(string fileName, string folderName, CancellationToken cancellationToken)
            => RunTrackedAsync("RestoreEntities", cancellationToken,
                linked => RestoreEntitiesCoreAsync(fileName, folderName, linked));

        #endregion 能力契约实现 [ISaveBackend]

        /// <summary>
        /// 完整实体恢复管线：读块 → 主线程恢复 → 写回，全程在途登记与链接令牌。
        /// </summary>
        private async UniTask RestoreEntitiesCoreAsync(string fileName, string folderName, CancellationToken cancellationToken)
        {
            SavePaths paths = SavePathResolver.ResolveSavePaths(fileName, folderName);
            Dictionary<string, byte[]> blocks = await ReadRawBlocksAsync(paths, cancellationToken);

            if (!MainThreadDispatcher.IsMainThread)
            {
                await UniTask.SwitchToMainThread(cancellationToken);
            }

            await SaveEntityPersistence.RestoreFromBlocksAsync(blocks, fileName, folderName, cancellationToken);
        }

        /// <summary>压缩提供方（<c>null</c> = 不压缩；无状态纯 .NET，工作线程调用安全）。</summary>
        internal CompressionStrategy CompressionProvider
        {
            get => m_CompressionProvider;
            set => m_CompressionProvider = value;
        }

        /// <summary>迁移回写开关（纯数据，工作线程读取安全）。</summary>
        internal bool MigrationWriteBack
        {
            get => m_MigrationWriteBack;
            set => m_MigrationWriteBack = value;
        }

        #region 生命周期 [LIFECYCLE]

        /// <summary>初始化存档处理器。由容器在构建期调用（主线程：校验存储后端配置，并后台清扫孤儿临时文件）。</summary>
        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;

        /// <summary>
        /// 初始化存档处理器。由容器在拓扑位驱动：容器编排（调试面板注册）以 Context 就位为闸随行。
        /// </summary>
        protected override void OnInit()
        {
            // 复活（已关闭实例重新装配）：换一份新的关闭协作者——旧实例的令牌已取消、登记已封口，滞留的旧在途操作只计入旧实例
            if (_shutdownCoordinator.IsShutdownRequested)
            {
                _shutdownCoordinator = new AsyncShutdownCoordinator();
            }

            if (m_StorageBackend == null)
            {
                LogUtility.Warning("[SaveService] Storage backend is not configured, falling back to FileSaveStorageBackend.");
            }

            // 后台先抬回上次写入中断留下的旧档，再清扫孤儿临时文件；根目录须在主线程解析（persistentDataPath 为 Unity API）。
            // 维护段经在途登记纳入关闭排空（OnShutdownAsync 会等它退出，预算兜底）；初始化与关闭竞态时登记被拒即跳过——不为正在关闭的服务做恢复。
            SaveStorageBackend backend = StorageBackend;
            string rootDirectory = BuildDataRootDirectory();
            // 云同步：待同步登记回调接到调度入口（-/+ 幂等——复活轮换不重复挂接）
            backend.PendingSyncChanged -= ScheduleCloudSync;
            backend.PendingSyncChanged += ScheduleCloudSync;
            AsyncShutdownCoordinator.InFlightScope maintenance;
            try
            {
                maintenance = _shutdownCoordinator.BeginOperation("SaveMaintenance");
            }
            catch (GameException)
            {
                return;
            }

            _ = RunMaintenanceAsync(maintenance, backend, rootDirectory);
        }

        /// <summary>
        /// 后台维护管线：恢复中断写入与清扫孤儿临时文件，随后启动补传上次会话的云同步余项；异常记日志不外抛，避免未观察任务异常。
        /// </summary>
        /// <remarks>维护段不接服务令牌、不因关闭中断：恢复在两步改名中途弃置会留半改名 journal 状态，跑完退出是安全边界；关闭排空对其只有等待语义，预算兜底。</remarks>
        private async UniTask RunMaintenanceAsync(AsyncShutdownCoordinator.InFlightScope inFlight, SaveStorageBackend backend, string rootDirectory)
        {
            try
            {
                await UniTask.SwitchToThreadPool();
                // 维护段持根级门，与所有存档 IO 互斥：恢复会在回退替换的两步改名中间把 journal 抬成主档，
                // 清空全部存档也可能与恢复对撞——持门写法与 TryDeleteAllSaveFiles 同一把根级门。
                GateScope scope = GateScope.EnterRoot(rootDirectory);
                scope.Wait();
                try
                {
                    backend.RecoverInterruptedWrites(rootDirectory);
                    backend.CleanupOrphanTempFiles(rootDirectory);
                }
                finally
                {
                    scope.Leave();
                }

                // 启动补传：云后端待同步日志加载成功即有待同步——离线存档与强退意图自愈，无需宿主配合
                if (backend.HasPendingSync)
                {
                    ScheduleCloudSync();
                }
            }
            catch (Exception exception)
            {
                LogUtility.Error(exception);
            }
            finally
            {
                inFlight.Dispose();
            }
        }

        /// <summary>
        /// 异步关闭：先停止接收新块操作并取消服务令牌，再按宿主配置的单服务预算排空在途；超时记 Fatal 后放行同步兜底。
        /// </summary>
        /// <remarks>
        /// 完成后同步 <see cref="OnShutdown"/> 只负责清槽与调试面板收尾。幂等：重复调用直接返回。 <br />
        /// 预算不自行约定：读 <see cref="GameAppSettings.ServiceShutdownTimeout"/>，容器外围计时同一来源；测试经 <br />
        /// <see cref="GameAppSettings.s_ServiceShutdownTimeoutForTests"/> 覆写。
        /// </remarks>
        public async UniTask OnShutdownAsync(CancellationToken cancellationToken)
        {
            if (_shutdownCoordinator.IsShutdownRequested)
            {
                return;
            }

            // 关停收尾：先启动收尾直通回传（不带合并窗；服务令牌未取消——预算耗尽由下方取消，
            // 被取消的回传留下待同步记录下次启动补传，镜像已提交不丢档），再停接收、排空——排空等的正是这次回传。
            CancellationTokenSource flushCts = StartCloudSyncFlush();
            _shutdownCoordinator.RequestShutdown();
            TimeSpan budget = GameAppSettings.ServiceShutdownTimeout;
            // 容器预算令牌与内层预算任一先到都停止排空：前者是外层收口时限，后者是服务自管时限
            bool drained = await _shutdownCoordinator.WaitDrainAsync(budget, cancellationToken);
            if (!drained)
            {
                flushCts?.Cancel();
                if (cancellationToken.IsCancellationRequested)
                {
                    // 宿主预算令牌先到：这不是本服务的排空超时，不记 Fatal、不上报超时遥测
                    LogUtility.Warning("[SaveService] Async shutdown was cancelled by the host budget token;" +
                                       " in-flight operations are aborted and sync cleanup proceeds.");
                }
                else
                {
                    // 内层排空超时与容器外围超时同属一类遥测：统一上报，避免外层未超时时该事件被漏掉
                    GameServices.ReportTelemetry(new TelemetryEvent(
                        ETelemetryEventKind.ServiceShutdownTimeout, GetType().FullName, 0, DateTime.UtcNow.Ticks));
                    LogUtility.Fatal("[SaveService] Async shutdown drain budget exceeded ({0}s); pending operations are" +
                                     " cancelled via the service token and sync cleanup proceeds. There is a chance of losing" +
                                     " the last write that has not yet hit the disk.",
                        budget.TotalSeconds);
                }
            }
        }

        /// <summary>
        /// 关闭存档处理器。由容器在关闭期驱动（注销/世界收口）：容器编排收尾随行。
        /// </summary>
        protected override void OnShutdown()
        {
            // 同步关闭也须立即封口：取消服务令牌、拒绝迟到登记——不能只靠 OnShutdownAsync 才关协调器
            _shutdownCoordinator.RequestShutdown();

            // 槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽
            if (State >= EServiceState.ShuttingDown)
            {
                SaveService.InvalidateHandler(this);
            }
        }

        #endregion

        #region 调试面板 [DEBUGGER PANELS]

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.RegisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.RegisterDebuggerWindow("Profiler/Save", new SaveServiceDebuggerWindow());
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.UnregisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.UnregisterDebuggerWindow("Profiler/Save");
        }

        #endregion









    }
}
