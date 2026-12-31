using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using Moirai.Atropos.Scene;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UObject = UnityEngine.Object;

namespace Service.Scene
{
    /// <summary>
    /// <see cref="DefaultSceneBackend.BeginLoadScene"/> 的后台收尾契约：无等待方发起的场景加载（含挂起加载解除挂起后） <br />
    /// 在底层真正完成后必须收尾登记——解除主场景在途互斥并派发 <c>onMainSceneChanged</c>，而非把加载永久挂在在途态。
    /// </summary>
    /// <remarks>
    /// 框架的挂起加载由 <c>BeginLoadScene</c> 同步发起、调用方经句柄解除挂起，没有 <c>LoadSceneAsync</c> 的等待续体； <br />
    /// 收尾续体要靠 PlayerLoop 推进 UniTask，EditMode 复现不了，故归 L2。夹具自建隔离世界，不触碰 <see cref="GameServices.Default"/>。
    /// </remarks>
    [TestFixture]
    public sealed class SceneBeginLoadPlayModeTests
    {
        private const string MAIN_A = "Assets/AssetRaw/Scenes/start.unity";
        private const string MAIN_B = "Assets/AssetRaw/Scenes/level_1000.unity";
        private const int MAX_FRAMES = 30;

        /// <summary>
        /// 可外部驱动的场景句柄替身：<see cref="IsCompleted"/> 是加载是否真正完成（含挂起解除后激活完成）的唯一读数。
        /// </summary>
        private sealed class ScriptedSceneHandle : AssetSceneHandle
        {
            public string Location;
            public bool IsCompleted;
            public int UnSuspendCount;
            public int ActivateCount;
            public int ReleaseCount;

            public override bool IsDone => IsCompleted;
            public override float Progress => IsCompleted ? 1f : 0.5f;
            public override string Error => string.Empty;
            public override UnityEngine.SceneManagement.Scene SceneObject => default;

            public override bool UnSuspend()
            {
                UnSuspendCount++;
                return true;
            }

            public override bool ActivateScene()
            {
                ActivateCount++;
                return true;
            }

            public override IAssetOperation UnloadAsync() => null;

            public override void Release() => ReleaseCount++;
        }

        /// <summary>
        /// 资源服务替身：只承接场景加载，返回可控的 <see cref="ScriptedSceneHandle"/>；其余成员不可达。
        /// </summary>
        private sealed class ScriptedAssetService : ServiceBase, IAssetService
        {
            public readonly Dictionary<string, ScriptedSceneHandle> Handles = new Dictionary<string, ScriptedSceneHandle>();

            public AssetSceneHandle LoadSceneAsync(string location, LoadSceneMode sceneMode, bool suspendLoad, uint priority, string packageName = "")
            {
                var handle = new ScriptedSceneHandle { Location = location };
                Handles[location] = handle;
                return handle;
            }

            private static Exception NotReached() => new AssertionException("ScriptedAssetService 只承接场景加载，不该被调用其它资源成员");

            public EAssetPlayMode PlayMode { get; set; }
            public string DefaultPackageName { get; set; }
            public string HostServerURL { get; set; }
            public string FallbackHostServerURL { get; set; }
            public EAssetLoadWayWebGL LoadResWayWebGL { get; set; }
            public string PackageVersion { get; set; }
            public bool AutoUnloadBundleWhenUnused { get; set; }
            public int DownloadingMaxNum { get; set; }
            public int FailedTryAgain { get; set; }
            public long Milliseconds { get; set; }
            public int AssetRecordCapacity { get; set; }
            public int AssetLeaseCapacity { get; set; }
            public int BindingOwnerCapacity { get; set; }
            public int BindingSlotCapacity { get; set; }
            public float IdleAssetExpireTime { get; set; }
            public int IdleAssetCapacity { get; set; }
            public IAssetBindingRegistry Bindings => throw NotReached();
            public string ApplicableGameVersion => throw NotReached();
            public int InternalResourceVersion => throw NotReached();
            public bool UpdatableWhilePlaying => throw NotReached();

            public UniTask<AssetPackageInitResult> InitializePackageAsync(string packageName, bool needInitManifest = false) => throw NotReached();
            public UniTask<bool> TryInitializePackageAsync(string packageName = "", string hostServerURL = "", string fallbackHostServerURL = "") => throw NotReached();
            public string GetPackageVersion(string customPackageName = "") => throw NotReached();
            public AssetPackageVersionResult RequestPackageVersion(bool appendTimeTicks = false, int timeout = 60, string customPackageName = "") => throw NotReached();
            public void SetRemoteServicesUrl(string defaultHostServer, string fallbackHostServer) => throw NotReached();
            public IAssetOperation LoadPackageManifestAsync(string packageVersion, int timeout = 60, string customPackageName = "") => throw NotReached();
            public IAssetDownloader CreateAssetDownloader(string customPackageName = "") => throw NotReached();
            public AssetClearCacheResult StartClearCache(EAssetClearMode clearMode, string customPackageName = "") => throw NotReached();
            public void ClearAllBundleFiles(string customPackageName = "") => throw NotReached();
            public void OnLowMemory() => throw NotReached();
            public void SetForceUnloadUnusedAssetsAction(Action<bool> action) => throw NotReached();
            public void UnloadUnusedAssets() => throw NotReached();
            public void UnloadUnusedAssets(bool force) => throw NotReached();
            public void ForceUnloadAllAssets() => throw NotReached();
            public void ForceUnloadUnusedAssets(bool performGCCollect) => throw NotReached();
            public bool IsNeedDownloadFromRemote(string location, string packageName = "") => throw NotReached();
            public long GetDownloadSize(string location, string packageName = "") => throw NotReached();
            public AssetInfoEntry[] GetAssetInfos(string tag, string packageName = "") => throw NotReached();
            public AssetInfoEntry[] GetAssetInfos(string[] tags, string packageName = "") => throw NotReached();
            public AssetInfoEntry GetAssetInfo(string location, string packageName = "") => throw NotReached();
            public EAssetHasResult HasAsset(string location, string packageName = "") => throw NotReached();
            public bool IsLocationValid(string location, string packageName = "") => throw NotReached();
            public bool TryGetLocationByGuid(string guid, out string location, string packageName = "") => throw NotReached();
            public GameObject LoadGameObject(string location, Transform parent = null, string packageName = "") => throw NotReached();
            public UniTask<GameObject> LoadGameObjectAsync(string location, Transform parent = null, CancellationToken cancellationToken = default, string packageName = "") => throw NotReached();
            public void WarmupAssetRecords(int assetCapacity, int leaseCapacity) => throw NotReached();
            public AssetLeaseHandle AcquireDirect(AssetKey key) => throw NotReached();
            public UniTask<AssetLeaseHandle> AcquireDirectAsync(AssetKey key, CancellationToken cancellationToken = default) => throw NotReached();
            public void Release(AssetLeaseHandle handle) => throw NotReached();
            public AssetLease<T> LoadLease<T>(AssetKey key) where T : UObject => throw NotReached();
            public AssetLease<T> LoadLease<T>(string location, string packageName = "") where T : UObject => throw NotReached();
            public UniTask<AssetLease<T>> LoadLeaseAsync<T>(AssetKey key, CancellationToken cancellationToken = default) where T : UObject => throw NotReached();
            public UniTask<AssetLease<T>> LoadLeaseAsync<T>(string location, CancellationToken cancellationToken = default, string packageName = "") where T : UObject => throw NotReached();
            public bool TryGetLeaseAsset(AssetLeaseHandle handle, out UObject asset) => throw NotReached();
            public AssetLeaseHandle AcquireBinding(AssetKey key) => throw NotReached();
            public bool TryAcquireBindingCached(AssetKey key, out AssetLeaseHandle handle) => throw NotReached();
            public UniTask<AssetLeaseHandle> AcquireBindingAsync(AssetKey key, CancellationToken cancellationToken) => throw NotReached();
            public UniTask<AssetLeaseHandle> AcquireSubAssetsBindingAsync(string location, string packageName, EAssetLeaseOption options, CancellationToken cancellationToken) => throw NotReached();
            public bool TryGetSubSpriteAsset(AssetLeaseHandle handle, string spriteName, out Sprite sprite) => throw NotReached();
            public bool TryGetLeaseAssetId(AssetLeaseHandle handle, out int assetId) => throw NotReached();
            public void SetLeaseOptions(AssetLeaseHandle handle, EAssetLeaseOption options) => throw NotReached();
            public AssetLeaseHandle AcquirePrefabSourceLease(string location, string packageName) => throw NotReached();
            public UniTask<AssetLeaseHandle> AcquirePrefabSourceLeaseAsync(string location, string packageName, CancellationToken cancellationToken) => throw NotReached();
            public void ProcessAssetMaintenance(float unscaledTime, int expireBudget, int destroySweepBudget) => throw NotReached();
            public int ReleaseAllUnusedAssetRecords() => throw NotReached();
            public void ForceReleaseAllAssetRecords() => throw NotReached();
            public int GetAssetInfos(AssetInfo[] results, int startIndex, int maxCount) => throw NotReached();
        }

        private ServiceWorld _world;
        private ScriptedAssetService _asset;
        private ISceneService _scene;
        private readonly List<string> _mainSceneChanges = new List<string>();

        [SetUp]
        public void SetUp()
        {
            _world = new ServiceWorld();
            _asset = new ScriptedAssetService();
            _world.Register(EServiceScopeKind.App, typeof(IAssetService), _asset);
            _world.Register(EServiceScopeKind.App, typeof(ISceneService), new DefaultSceneBackend());
            _world.Initialize();

            Assert.IsTrue(_world.TryGetService(out _scene), "场景服务应可解析");
            _scene.onMainSceneChanged += _mainSceneChanges.Add;
        }

        [TearDown]
        public void TearDown()
        {
            if (_scene != null)
            {
                _scene.onMainSceneChanged -= _mainSceneChanges.Add;
            }

            _scene = null;
            _asset = null;
            _world?.Dispose();
            _world = null;
            _mainSceneChanges.Clear();
        }

        private IEnumerator WaitUntil(Func<bool> predicate, string message)
        {
            int frames = 0;
            while (!predicate() && frames < MAX_FRAMES)
            {
                frames++;
                yield return null;
            }

            Assert.IsTrue(predicate(), $"{message}（已等待 {frames} 帧）");
        }

        [UnityTest]
        public IEnumerator BeginLoadScene_Unsuspended_CompletesInBackground_AndReleasesMainGate()
        {
            SceneHandle handle = _scene.BeginLoadScene(MAIN_A, LoadSceneMode.Single);
            Assert.IsTrue(handle.IsValid, "同步发起应返回有效句柄");

            ScriptedSceneHandle assetHandle = _asset.Handles[MAIN_A];
            assetHandle.IsCompleted = true;

            yield return WaitUntil(() => _scene.CurrentMainSceneName == MAIN_A,
                "BeginLoadScene 无等待方，底层完成后后台收尾应完成主场景登记并派发事件");
            CollectionAssert.Contains(_mainSceneChanges, MAIN_A, "主场景切换事件应派发一次");

            // 在途互斥已解除：可以继续发起下一次主场景加载
            SceneHandle next = _scene.BeginLoadScene(MAIN_B, LoadSceneMode.Single);
            Assert.IsTrue(next.IsValid, "主场景在途互斥应随收尾解除，后续主场景加载不得再被拒绝");

            _asset.Handles[MAIN_B].IsCompleted = true;
            yield return WaitUntil(() => _scene.CurrentMainSceneName == MAIN_B, "第二场主场景也应正常收尾");
        }

        [UnityTest]
        public IEnumerator BeginLoadScene_Suspended_CompletesAfterUnSuspend_AndReleasesMainGate()
        {
            SceneHandle handle = _scene.BeginLoadScene(MAIN_A, LoadSceneMode.Single, suspendLoad: true);
            Assert.IsTrue(handle.IsValid);

            ScriptedSceneHandle assetHandle = _asset.Handles[MAIN_A];
            yield return null;

            // 挂起在途期间主场景互斥仍成立
            Assert.Throws<GameException>(() => _scene.BeginLoadScene(MAIN_B, LoadSceneMode.Single),
                "挂起中的主场景仍应占据在途位，拒绝并发主场景加载");

            // 解除挂起后底层真正完成（真实后端在 AllowSceneActivation 后异步激活）
            Assert.IsTrue(_scene.UnSuspend(handle), "按句柄解除挂起应成功");
            Assert.AreEqual(1, assetHandle.UnSuspendCount, "解除挂起应透传到资源句柄");
            assetHandle.IsCompleted = true;

            yield return WaitUntil(() => _scene.CurrentMainSceneName == MAIN_A,
                "挂起加载在解除挂起并完成后应后台收尾（解除在途互斥）");
            CollectionAssert.Contains(_mainSceneChanges, MAIN_A);

            SceneHandle next = _scene.BeginLoadScene(MAIN_B, LoadSceneMode.Single);
            Assert.IsTrue(next.IsValid, "挂起加载收尾后，下一次主场景加载不得再被在途互斥拒绝");
            _asset.Handles[MAIN_B].IsCompleted = true;
            yield return WaitUntil(() => _scene.CurrentMainSceneName == MAIN_B, "第二场主场景也应正常收尾");
        }
    }
}
