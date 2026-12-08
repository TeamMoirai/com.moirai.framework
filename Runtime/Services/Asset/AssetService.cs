using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Debugger;
using UnityEngine;
using UObject = UnityEngine.Object;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// 资源管理器外观（Facade）：统一的静态资源入口，提供资源加载、缓存、租约与绑定接口；后端经 <see cref="AssetServiceSettings"/> 选择。
    /// </summary>
    /// <remarks>
    /// 懒装配优先从 <see cref="AssetServiceSettings"/> 解析，未配置则回退 <see cref="CreateDefaultHandler"/>； <br />
    /// <see cref="Handler"/> 由 <c>ProviderHandlerHostGenerator</c> 源生成，线程安全懒加载。
    /// 服务未就绪（未注册/未初始化）时按读写分界：写成员（租约取用与归还、预热、卸载、实例化等）经 <c>RequireHandler()</c> 抛 <see cref="GameException"/> fail-fast； <br />
    /// 读成员降级为默认值（<c>HasAsset</c> 报 <c>NotExist</c>、<c>IsLocationValid</c> 报 false）。 <br />
    /// 例外：<see cref="LoadSceneAsync"/> 未就绪时返回 <c>null</c>，是其消费者的既定契约。
    /// </remarks>
    [ProviderHandlerHost(typeof(IAssetService), typeof(YooAssetBackend))]
    public static partial class AssetService
    {
        #region 驱动状态 [DRIVE STATE]

#if UNITY_EDITOR
        /// <summary>
        /// 重置维护驱动状态：兼容关闭 Domain Reload 的编辑器工作流（进入 Play 时清空上一会话残留）。
        /// </summary>
        /// <remarks>归位口径与 <see cref="OnHandlerShuttingDown"/> 一致，兜底未经正常关停的异常退出。</remarks>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ResetStatics() => AssetMaintenanceState.Reset();
#endif

        #endregion

        #region 生命周期 [LIFECYCLE]

        /// <summary>
        /// 从 <see cref="AssetServiceSettings"/> 解析资源处理器。
        /// </summary>
        /// <remarks>由生成的懒装配链调用（预热在入图期、懒加载在世界就绪后）；解析出的实例经容器登记契约绑定。</remarks>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static IAssetService GetHandlerFromSettings()
        {
            IAssetService handler = AssetServiceSettings.AssetBackend;
            if (handler == null)
            {
                // [SerializeReference] 类型名对不上时 Unity 只把字段还原成 null、不报错；
                // 这里必须留下痕迹，否则「静默换默认后端」在构建里完全看不见。
                LogUtility.Error(
                    "AssetServiceSettings.m_AssetServiceHandler resolved to null " +
                    "(SerializeReference type missing or field unset). Falling back to CreateDefaultHandler().");
            }

            return handler;
        }

        /// <summary>
        /// 容器编排（后端 OnInit 经 Manager 钩子调用）：配置推送、后端初始化、自检、低内存订阅与调试面板。
        /// </summary>
        internal static void OnHandlerInitialized(IAssetService handler, IDebuggerService debugger)
        {
            // 远程地址（更新系统单源）与通用配置（资源设置单源）经设置政策推送
            AssetSettingsPolicy.PushBackendSettings(handler);
            handler.SetForceUnloadUnusedAssetsAction(RequestForceUnloadUnusedAssets);

            // 初始化后端（创建默认包与绑定服务）——Initialize 随契约瘦身移出 IAssetService，经能力契约协商调用
            (handler as IAssetServiceBackend ?? throw new GameException(StringUtility.Format(
                "AssetService.OnHandlerInitialized: 后端 '{0}' 未实现 IAssetServiceBackend 能力契约（后端初始化）。" +
                "内建路径：派生 AssetBackend；框架友元程序集可直接实现该 internal 契约。",
                handler?.GetType().FullName))).Initialize();
            // 配置自检：只报不改，判据住在设置类里（构建期检查复用同一份，见 Editor 侧
            // AssetSettingsBuildValidator），这里只负责在启动时打一次。
            AssetSettingsPolicy.ReportStartupConfiguration();

            // 引擎全局回调只挂一次扇出入口；各 Handler 按实例登记，隔离世界互不误转发
            AssetMaintenanceState.RegisterLowMemoryHandler(handler, handler.OnLowMemory);
            if (!AssetMaintenanceState.LowMemorySubscribed)
            {
                Application.lowMemory += OnLowMemory;
                AssetMaintenanceState.LowMemorySubscribed = true;
            }

            debugger.RegisterDebuggerWindow("Profiler/Resource", new AssetServiceDebuggerWindow());
        }

        /// <summary>
        /// 容器收尾（后端 OnShutdown 经 Manager 钩子调用）：低内存退订、调试面板注销与维护驱动状态归零。
        /// </summary>
        /// <param name="handler">退订的后端实例（只摘本实例的低内存登记）。</param>
        internal static void OnHandlerShuttingDown(IAssetService handler, IDebuggerService debugger)
        {
            debugger?.UnregisterDebuggerWindow("Profiler/Resource");

            if (AssetMaintenanceState.UnregisterLowMemoryHandler(handler) &&
                AssetMaintenanceState.LowMemorySubscribed)
            {
                Application.lowMemory -= OnLowMemory;
                AssetMaintenanceState.LowMemorySubscribed = false;
            }

            AssetMaintenanceState.ResetDriveState();
        }

        /// <summary>
        /// 每帧驱动：无用资源卸载调度 + GC 节流（后端 IServiceTickable.Tick 经 Manager 钩子进入）。
        /// </summary>
        internal static void TickMaintenance(IAssetService handler)
        {
            AssetMaintenancePolicy policy = AssetSettingsPolicy.ReadMaintenancePolicy();
            float minInterval = policy.MinUnloadInterval;
            float maxInterval = policy.MaxUnloadInterval;
            bool useSystem = policy.UseSystemUnload;
            int expirePerFrame = policy.ExpireProcessCountPerFrame;
            int expireWhenUnloading = policy.ExpireProcessCountWhenUnloading;
            int destroySweepBudget = policy.DestroySweepBudget;
            float minGCInterval = policy.MinGCCollectInterval;

            bool operationInFlight = AssetMaintenanceState.s_AsyncOperation != null;
            bool shouldUnloadUnusedAssets = ShouldUnloadUnusedAssets(
                operationInFlight,
                AssetMaintenanceState.s_LastUnloadElapsedSeconds,
                AssetMaintenanceState.s_ForceUnloadUnusedAssets,
                AssetMaintenanceState.s_PreorderUnloadUnusedAssets,
                minInterval,
                maxInterval);

            int expireProcessCount = ResolveExpireProcessCount(shouldUnloadUnusedAssets, expirePerFrame, expireWhenUnloading);
            handler.ProcessAssetMaintenance(Time.unscaledTime, expireProcessCount, destroySweepBudget);

            AssetMaintenanceState.s_LastUnloadElapsedSeconds += Time.unscaledDeltaTime;
            AssetMaintenanceState.s_LastGCCollectElapsedSeconds += Time.unscaledDeltaTime;
            if (shouldUnloadUnusedAssets)
            {
                bool force = AssetMaintenanceState.s_ForceUnloadUnusedAssets;
                bool useSystemUnload = AssetMaintenanceState.s_ForceSystemUnloadUnusedAssets && useSystem;
                AssetMaintenanceState.s_ForceUnloadUnusedAssets = false;
                AssetMaintenanceState.s_ForceSystemUnloadUnusedAssets = false;
                AssetMaintenanceState.s_PreorderUnloadUnusedAssets = false;
                AssetMaintenanceState.s_LastUnloadElapsedSeconds = 0f;
                handler.UnloadUnusedAssets(force);
                AssetMaintenanceState.s_AsyncOperation = useSystemUnload ? Resources.UnloadUnusedAssets() : null;
                LogUtility.Verbose("Unload unused assets...");
            }

            if (AssetMaintenanceState.s_AsyncOperation == null && AssetMaintenanceState.s_PerformGCCollect)
            {
                TryCollectGarbage(minGCInterval);
            }

            if (AssetMaintenanceState.s_AsyncOperation is { isDone: true })
            {
                AssetMaintenanceState.s_AsyncOperation = null;
                if (AssetMaintenanceState.s_PerformGCCollect)
                {
                    TryCollectGarbage(minGCInterval);
                }
            }
        }

        #endregion

        #region 属性 [PROPERTIES]

        /// <summary>是否已经初始化（判据同时覆盖服务生命周期与后端自身的就绪口径）。</summary>
        /// <remarks>
        /// 服务态 Initialized 不代表后端可用：YooAsset 包在 <c>InitializePackageAsync</c> 里才就绪，
        /// 正式引导前的窗口期（如 PlayMode 测试环境）服务已装配而包未初始化，
        /// 只查生命周期会让同步读路径误走 <see cref="RequireHandler"/> 而炸在包未就绪上。
        /// </remarks>
        public static bool IsInitialized
        {
            get
            {
                if (Internal_PeekHandler() is not IService service || !GameServices.IsReady(service))
                {
                    return false;
                }

                return Internal_PeekHandler() is IAssetServiceBackend backend && backend.IsInitialized;
            }
        }

        /// <summary>默认资源包名称。</summary>
        public static string DefaultPackageName
        {
            get => Internal_PeekHandler()?.DefaultPackageName;
            set => RequireHandler().DefaultPackageName = value;
        }

        /// <summary>运行模式。</summary>
        public static EAssetPlayMode PlayMode
        {
            get => AssetSettingsPolicy.PlayMode;
            set => AssetSettingsPolicy.PlayMode = value;
        }

        /// <summary>资源绑定服务。</summary>
        public static IAssetBindingRegistry Bindings => Internal_PeekHandler()?.Bindings;

        /// <summary>热更 URL，资源服务器地址。</summary>
        public static string HostServerURL
        {
            get => Internal_PeekHandler()?.HostServerURL;
            set => RequireHandler().HostServerURL = value;
        }

        /// <summary>备用热更 URL。</summary>
        public static string FallbackHostServerURL
        {
            get => Internal_PeekHandler()?.FallbackHostServerURL;
            set => RequireHandler().FallbackHostServerURL = value;
        }

        /// <summary>WebGL 平台加载本地资源/加载远程资源。</summary>
        public static EAssetLoadWayWebGL LoadResWayWebGL
        {
            get => Internal_PeekHandler()?.LoadResWayWebGL ?? EAssetLoadWayWebGL.Undefined;
            set => RequireHandler().LoadResWayWebGL = value;
        }

        /// <summary>获取当前资源适用的游戏版本号。</summary>
        public static string ApplicableGameVersion => Internal_PeekHandler()?.ApplicableGameVersion;

        /// <summary>获取当前内部资源版本号。</summary>
        public static int InternalResourceVersion => Internal_PeekHandler()?.InternalResourceVersion ?? 0;

        /// <summary>当前最新的包裹版本。</summary>
        public static string PackageVersion
        {
            get => Internal_PeekHandler()?.PackageVersion;
            set => RequireHandler().PackageVersion = value;
        }

        /// <summary>是否边玩边下载。</summary>
        public static bool UpdatableWhilePlaying => Internal_PeekHandler()?.UpdatableWhilePlaying ?? false;

        #endregion

        #region 运行时配置 [RUNTIME CONFIGURATION]

        /// <summary>自动释放资源引用计数为 0 的资源包。</summary>
        public static bool AutoUnloadBundleWhenUnused
        {
            get => Internal_PeekHandler()?.AutoUnloadBundleWhenUnused ?? false;
            set => RequireHandler().AutoUnloadBundleWhenUnused = value;
        }

        /// <summary>同时下载的最大数目。</summary>
        public static int DownloadingMaxNum
        {
            get => Internal_PeekHandler()?.DownloadingMaxNum ?? 0;
            set => RequireHandler().DownloadingMaxNum = value;
        }

        /// <summary>下载失败重试次数。</summary>
        public static int FailedTryAgain
        {
            get => Internal_PeekHandler()?.FailedTryAgain ?? 0;
            set => RequireHandler().FailedTryAgain = value;
        }

        /// <summary>异步系统每帧执行消耗的最大时间切片（单位：毫秒）。</summary>
        public static long Milliseconds
        {
            get => Internal_PeekHandler()?.Milliseconds ?? 0L;
            set => RequireHandler().Milliseconds = value;
        }

        #endregion

        #region 容量与过期 [CAPACITY & EXPIRY]

        /// <summary>资源记录预热容量。</summary>
        public static int AssetRecordCapacity
        {
            get => Internal_PeekHandler()?.AssetRecordCapacity ?? 0;
            set => RequireHandler().AssetRecordCapacity = value;
        }

        /// <summary>资源租约预热容量。</summary>
        public static int AssetLeaseCapacity
        {
            get => Internal_PeekHandler()?.AssetLeaseCapacity ?? 0;
            set => RequireHandler().AssetLeaseCapacity = value;
        }

        /// <summary>绑定所有者预热容量。</summary>
        public static int BindingOwnerCapacity
        {
            get => Internal_PeekHandler()?.BindingOwnerCapacity ?? 0;
            set => RequireHandler().BindingOwnerCapacity = value;
        }

        /// <summary>绑定槽位预热容量。</summary>
        public static int BindingSlotCapacity
        {
            get => Internal_PeekHandler()?.BindingSlotCapacity ?? 0;
            set => RequireHandler().BindingSlotCapacity = value;
        }

        /// <summary>无引用资源句柄进入 Idle 后的过期秒数。</summary>
        public static float IdleAssetExpireTime
        {
            get => Internal_PeekHandler()?.IdleAssetExpireTime ?? 0;
            set => RequireHandler().IdleAssetExpireTime = value;
        }

        /// <summary>空闲资源记录容量上限：超过即淘汰最长空闲者，不必等到 <see cref="IdleAssetExpireTime"/> 到期。</summary>
        /// <remarks>调小该值会立即释放多余的空闲记录。</remarks>
        public static int IdleAssetCapacity
        {
            get => Internal_PeekHandler()?.IdleAssetCapacity ?? 0;
            set => RequireHandler().IdleAssetCapacity = value;
        }

        /// <summary>
        /// 预热资源记录。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void WarmupAssetRecords(int assetCapacity, int leaseCapacity) =>
            RequireHandler().WarmupAssetRecords(assetCapacity, leaseCapacity);

        /// <summary>
        /// 批量获取资源信息。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int GetAssetInfos(AssetInfo[] results, int startIndex, int maxCount) =>
            Internal_PeekHandler()?.GetAssetInfos(results, startIndex, maxCount) ?? 0;

#if UNITY_EDITOR
        /// <summary>
        /// 在途租约来源快照（仅编辑器）：带来源的租约写进 results，返回写入条数；out 计全部在途与其中带来源的。
        /// </summary>
        internal static int GetLeaseSourceInfos(AssetLeaseSourceInfo[] results, int startIndex, int maxCount,
            out int outstandingCount, out int sourcedCount)
        {
            if (Internal_PeekHandler() is IAssetLeaseDiagnostics diagnostics)
            {
                return diagnostics.GetLeaseSourceInfos(results, startIndex, maxCount, out outstandingCount, out sourcedCount);
            }

            outstandingCount = 0;
            sourcedCount = 0;
            return 0;
        }
#endif

        #endregion

        #region 初始化 [INITIALIZATION]

        /// <summary>
        /// 初始化资源包并返回初始化结果。<paramref name="needInitManifest"/> 为 true 时顺带请求并更新清单。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<AssetPackageInitResult> InitializePackageAsync(string customPackageName, bool needInitManifest = false) =>
            Internal_PeekHandler()?.InitializePackageAsync(customPackageName, needInitManifest) ?? UniTask.FromResult<AssetPackageInitResult>(null);

        /// <summary>
        /// 初始化资源包并收成成败布尔（不更新清单）。
        /// </summary>
        /// <remarks>非空的 host / fallback 先写入 <see cref="HostServerURL"/> / <see cref="FallbackHostServerURL"/> 再初始化； <br />
        /// 并发去重与幂等语义同 <see cref="InitializePackageAsync"/>。</remarks>
        /// <param name="packageName">资源包名称。为空时使用默认资源包。</param>
        /// <param name="hostServerURL">资源服务器地址。非空时写入 <see cref="HostServerURL"/>。</param>
        /// <param name="fallbackHostServerURL">备用资源服务器地址。非空时写入 <see cref="FallbackHostServerURL"/>。</param>
        /// <returns>初始化是否成功。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<bool> TryInitializePackageAsync(string packageName = "", string hostServerURL = "", string fallbackHostServerURL = "") =>
            Internal_PeekHandler()?.TryInitializePackageAsync(packageName, hostServerURL, fallbackHostServerURL) ?? UniTask.FromResult(false);

        #endregion

        #region 租约 API [LEASE API]

        /// <summary>
        /// 使用显式资源 Key 获取一个直接资源租约。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AssetLeaseHandle AcquireDirect(AssetKey key) => RequireHandler().AcquireDirect(key);

        /// <summary>
        /// 异步获取一个直接资源租约。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<AssetLeaseHandle> AcquireDirectAsync(AssetKey key, CancellationToken cancellationToken = default) =>
            RequireHandler().AcquireDirectAsync(key, cancellationToken);

        /// <summary>
        /// 释放一个显式资源租约。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Release(AssetLeaseHandle handle) => RequireHandler().Release(handle);

        /// <summary>
        /// 同步加载资源并返回资源租约。调用方必须在不再使用资源时调用 Dispose 释放租约。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AssetLease<T> LoadLease<T>(AssetKey key) where T : UObject =>
            RequireHandler().LoadLease<T>(key);

        /// <summary>
        /// 同步加载资源并返回资源租约。调用方必须在不再使用资源时调用 Dispose 释放租约。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AssetLease<T> LoadLease<T>(string location, string packageName = "") where T : UObject =>
            RequireHandler().LoadLease<T>(location, packageName);

        /// <summary>
        /// 异步加载资源并返回资源租约。调用方必须在不再使用资源时调用 Dispose 释放租约。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<AssetLease<T>> LoadLeaseAsync<T>(AssetKey key, CancellationToken cancellationToken = default) where T : UObject =>
            RequireHandler().LoadLeaseAsync<T>(key, cancellationToken);

        /// <summary>
        /// 异步加载资源并返回资源租约。调用方必须在不再使用资源时调用 Dispose 释放租约。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<AssetLease<T>> LoadLeaseAsync<T>(string location, CancellationToken cancellationToken = default, string packageName = "") where T : UObject =>
            RequireHandler().LoadLeaseAsync<T>(location, cancellationToken, packageName);

        /// <summary>
        /// 按定位地址取资产，不把租约交给调用方：运行期取租约、读出对象后即刻归还；服务未初始化时（编辑器的预览与工具面）直读 <c>AssetDatabase</c>，不建记录也不取租约。
        /// </summary>
        /// <remarks>
        /// 运行期归还时带 <see cref="EAssetLeaseOption.KeepAliveOnRelease"/>，取到的对象在 <see cref="IdleAssetExpireTime"/> 窗口内不会被卸载；
        /// 窗口过后资产可能已被卸载，此时调用方长期存着的裸引用会变成已销毁对象 —— 需要每帧回读本入口取值，不要把结果跨长周期保存。
        /// </remarks>
        /// <param name="location">资源定位地址。</param>
        /// <param name="asset">取到的资产，失败为 <c>null</c>。</param>
        /// <param name="packageName">资源包名称。为空时使用默认资源包。</param>
        /// <returns>地址为空或取不到时为 <c>false</c>。不支持同步取的后端（如 Addressables）在其契约下仍会抛错。</returns>
        public static bool TryLoadAsset<T>(string location, out T asset, string packageName = "") where T : UObject
        {
            asset = null;
            if (string.IsNullOrEmpty(location))
            {
                return false;
            }

            if (IsInitialized)
            {
                using var lease = RequireHandler().LoadLease<T>(location, packageName);
                RequireHandler().SetLeaseOptions(lease.Handle, EAssetLeaseOption.KeepAliveOnRelease);
                asset = lease.Asset;
                return asset != null;
            }
#if UNITY_EDITOR
            asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(location);
            return asset != null;
#else
            return false;
#endif
        }

        /// <summary>
        /// <see cref="TryLoadAsset{T}"/> 的异步版。异步方法不能带 <c>out</c> 参数，故以 <c>null</c> 表失败。
        /// </summary>
        /// <remarks>保活窗口与长期持有约束同 <see cref="TryLoadAsset{T}"/>。</remarks>
        public static async UniTask<T> TryLoadAssetAsync<T>(string location,
            CancellationToken cancellationToken = default, string packageName = "") where T : UObject
        {
            if (string.IsNullOrEmpty(location))
            {
                return null;
            }

            if (IsInitialized)
            {
                using var lease = await RequireHandler().LoadLeaseAsync<T>(location, cancellationToken, packageName);
                RequireHandler().SetLeaseOptions(lease.Handle, EAssetLeaseOption.KeepAliveOnRelease);
                return lease.Asset;
            }
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(location);
#else
            return null;
#endif
        }

        /// <summary>
        /// 按资源 GUID 解析定位地址：运行期由后端清单解析（须收录资源 GUID）；服务未就绪时（编辑器的预览与工具面）直读 <c>AssetDatabase</c>。
        /// </summary>
        /// <remarks>
        /// 是可序列化弱引用 <see cref="AssetReference"/> 的后端解析入口；YooAsset 后端要求收集器设置勾选 IncludeAssetGUID。
        /// </remarks>
        /// <param name="guid">资源 GUID。</param>
        /// <param name="location">解析出的定位地址；失败为 <c>null</c>。</param>
        /// <param name="packageName">资源包名称。为空时使用默认资源包。</param>
        /// <returns>解析成功为 <c>true</c>。</returns>
        public static bool TryGetLocationFromGuid(string guid, out string location, string packageName = "")
        {
            location = null;
            if (string.IsNullOrEmpty(guid))
            {
                return false;
            }

            if (IsInitialized)
            {
                return RequireHandler().TryGetLocationByGuid(guid, out location, packageName);
            }

#if UNITY_EDITOR
            string assetPath = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(assetPath))
            {
                return false;
            }

            location = assetPath;
            return true;
#else
            return false;
#endif
        }

        /// <summary>
        /// 尝试从资源租约中读取 Unity 资源对象。
        /// </summary>
        public static bool TryGetLeaseAsset(AssetLeaseHandle handle, out UObject asset)
        {
            if (Internal_PeekHandler() == null)
            {
                asset = null;
                return false;
            }

            return Internal_PeekHandler().TryGetLeaseAsset(handle, out asset);
        }

        #endregion

        #region 资源回收 [ASSET RECYCLING]

        /// <summary>
        /// 资源回收（卸载引用计数为零的资源）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void UnloadUnusedAssets() => RequireHandler().UnloadUnusedAssets();

        /// <summary>
        /// 资源回收。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void UnloadUnusedAssets(bool force) => RequireHandler().UnloadUnusedAssets(force);

        /// <summary>
        /// 强制回收所有资源。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ForceUnloadAllAssets() => RequireHandler().ForceUnloadAllAssets();

        /// <summary>
        /// 强制执行释放未被使用的资源。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ForceUnloadUnusedAssets(bool performGCCollect) => RequireHandler().ForceUnloadUnusedAssets(performGCCollect);

        /// <summary>
        /// 检查资源是否存在。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static EAssetHasResult HasAsset(string location, string packageName = "") =>
            Internal_PeekHandler()?.HasAsset(location, packageName) ?? EAssetHasResult.NotExist;

        /// <summary>
        /// 检查资源定位地址是否有效。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsLocationValid(string location, string packageName = "") =>
            Internal_PeekHandler()?.IsLocationValid(location, packageName) ?? false;

        /// <summary>
        /// 检查资源是否需要从远端下载。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsNeedDownloadFromRemote(string location, string packageName = "") =>
            Internal_PeekHandler()?.IsNeedDownloadFromRemote(location, packageName) ?? false;

        /// <summary>
        /// 获取资源需要从远端下载的字节数。
        /// </summary>
        /// <param name="location">资源的定位地址。</param>
        /// <param name="packageName">指定资源包的名称。不传使用默认资源包。</param>
        /// <returns>待下载字节数；服务不可用时返回 -1。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static long GetDownloadSize(string location, string packageName = "") =>
            Internal_PeekHandler()?.GetDownloadSize(location, packageName) ?? -1L;

        /// <summary>
        /// 获取资源信息列表。服务未就绪时返回空数组而非 null——调用方按列表消费，null 会把「没起来」伪装成 NRE。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AssetInfoEntry[] GetAssetInfos(string resTag, string packageName = "") =>
            Internal_PeekHandler()?.GetAssetInfos(resTag, packageName) ?? Array.Empty<AssetInfoEntry>();

        /// <summary>
        /// 获取资源信息列表。服务未就绪时返回空数组而非 null——调用方按列表消费，null 会把「没起来」伪装成 NRE。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AssetInfoEntry[] GetAssetInfos(string[] tags, string packageName = "") =>
            Internal_PeekHandler()?.GetAssetInfos(tags, packageName) ?? Array.Empty<AssetInfoEntry>();

        /// <summary>
        /// 获取资源信息。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AssetInfoEntry GetAssetInfo(string location, string packageName = "") =>
            Internal_PeekHandler()?.GetAssetInfo(location, packageName) ?? default;

        /// <summary>
        /// 低内存行为。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void OnLowMemory() => AssetMaintenanceState.RaiseLowMemory();

        /// <summary>
        /// 低内存回调保护。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void SetForceUnloadUnusedAssetsAction(Action<bool> action) =>
            RequireHandler().SetForceUnloadUnusedAssetsAction(action);

        /// <summary>
        /// 请求强制执行释放未被使用的资源。
        /// </summary>
        /// <param name="performGCCollect">是否使用垃圾回收。</param>
        private static void RequestForceUnloadUnusedAssets(bool performGCCollect)
        {
            AssetMaintenanceState.s_ForceUnloadUnusedAssets = true;
            if (performGCCollect)
            {
                AssetMaintenanceState.s_PerformGCCollect = true;
                AssetMaintenanceState.s_ForceSystemUnloadUnusedAssets = true;
            }
        }

        private static void TryCollectGarbage(float minInterval)
        {
            if (AssetMaintenanceState.s_LastGCCollectElapsedSeconds < minInterval) return;

            // 时序已在 UnloadUnusedAssets 完成之后（见 Tick）。档位用 GCCollectionMode.Optimized——
            // netstandard2.0/Unity 2022.3 均在；不是 .NET 9 的 GCCollectOptimizationOption。
            LogUtility.Verbose("GC.Collect...");
            AssetMaintenanceState.s_PerformGCCollect = false;
            AssetMaintenanceState.s_LastGCCollectElapsedSeconds = 0f;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized);
        }

        #endregion

        #region 资源加载 [ASSET LOADING]

        /// <summary>
        /// 同步加载游戏物体并实例化。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static GameObject LoadGameObject(string location, Transform parent = null, string packageName = "") =>
            RequireHandler().LoadGameObject(location, parent, packageName);

        /// <summary>
        /// 异步加载游戏物体并实例化。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask<GameObject> LoadGameObjectAsync(string location, Transform parent = null, CancellationToken cancellationToken = default, string packageName = "") =>
            RequireHandler().LoadGameObjectAsync(location, parent, cancellationToken, packageName);

        #endregion

        #region 场景加载 [SCENE LOADING]

        /// <summary>
        /// 通过资源系统异步加载场景，场景资源经当前配置的资源后端（YooAsset、Addressable 等）管线加载。
        /// </summary>
        /// <remarks>由 <see cref="Scene.SceneService"/> 的默认后端调用，实现场景加载与资源系统的统一。</remarks>
        /// <param name="location">场景资源定位地址。</param>
        /// <param name="sceneMode">场景加载模式。</param>
        /// <param name="suspendLoad">是否挂起加载（加载至待激活状态后保持挂起）。</param>
        /// <param name="priority">加载优先级。</param>
        /// <param name="packageName">资源包名称。为空时使用默认资源包。</param>
        /// <returns>场景加载句柄；服务未就绪时返回 null。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AssetSceneHandle LoadSceneAsync(string location, UnityEngine.SceneManagement.LoadSceneMode sceneMode, bool suspendLoad, uint priority, string packageName = "") =>
            Internal_PeekHandler()?.LoadSceneAsync(location, sceneMode, suspendLoad, priority, packageName);

        #endregion

        #region 包管理 [PACKAGE MANAGEMENT]

        /// <summary>
        /// 获取当前资源包版本。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetPackageVersion(string customPackageName = "") =>
            Internal_PeekHandler()?.GetPackageVersion(customPackageName);

        /// <summary>
        /// 异步更新最新包的版本。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AssetPackageVersionResult RequestPackageVersion(bool appendTimeTicks = false, int timeout = 60, string customPackageName = "") =>
            Internal_PeekHandler()?.RequestPackageVersion(appendTimeTicks, timeout, customPackageName);

        /// <summary>
        /// 设置远程服务 URL。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void SetRemoteServicesUrl(string defaultHostServer, string fallbackHostServer) =>
            Internal_PeekHandler()?.SetRemoteServicesUrl(defaultHostServer, fallbackHostServer);

        /// <summary>
        /// 向网络端请求并更新清单。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static IAssetOperation LoadPackageManifestAsync(string packageVersion, int timeout = 60, string customPackageName = "") =>
            Internal_PeekHandler()?.LoadPackageManifestAsync(packageVersion, timeout, customPackageName);

        /// <summary>
        /// 创建资源下载器，用于下载当前资源版本所有的资源包文件。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static IAssetDownloader CreateAssetDownloader(string customPackageName = "") =>
            Internal_PeekHandler()?.CreateAssetDownloader(customPackageName);

        /// <summary>
        /// 清理包裹未使用的缓存文件。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AssetClearCacheResult StartClearCache(EAssetClearMode clearMode, string customPackageName = "") =>
            Internal_PeekHandler()?.StartClearCache(clearMode, customPackageName);

        /// <summary>
        /// 清理沙盒路径。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ClearAllBundleFiles(string customPackageName = "") =>
            Internal_PeekHandler()?.ClearAllBundleFiles(customPackageName);

        #endregion

        #region 调度决策（纯函数，供回归测试）[SCHEDULING DECISIONS]

        /// <summary>
        /// 判定本帧是否应触发无用资源卸载。
        /// </summary>
        /// <param name="operationInFlight">是否已有卸载操作在途。</param>
        /// <param name="elapsedSinceLastUnload">距上次卸载的经过秒数。</param>
        /// <param name="forceRequested">是否被强制请求。</param>
        /// <param name="preorderRequested">是否被预约请求（低优先级提前卸载）。</param>
        /// <param name="minInterval">预约请求生效所需的最小间隔。</param>
        /// <param name="maxInterval">无请求时的最大间隔。</param>
        /// <returns>是否应触发卸载。</returns>
        internal static bool ShouldUnloadUnusedAssets(bool operationInFlight, float elapsedSinceLastUnload,
            bool forceRequested, bool preorderRequested, float minInterval, float maxInterval)
        {
            return !operationInFlight &&
                   (forceRequested ||
                    elapsedSinceLastUnload >= maxInterval ||
                    preorderRequested && elapsedSinceLastUnload >= minInterval);
        }

        /// <summary>
        /// 计算本帧过期处理预算：常态按每帧配额，进入卸载帧时提升至上限且不低于常态值。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int ResolveExpireProcessCount(bool shouldUnload, int perFrameCount, int whenUnloadingCount)
        {
            return Mathf.Max(shouldUnload ? whenUnloadingCount : 0, perFrameCount);
        }

        #endregion
    }
}
