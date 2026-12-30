#if UNITY_EDITOR
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// 编辑态无服务世界时的只读直读兜底契约实例。
    /// </summary>
    /// <remarks>
    /// 由 <see cref="GameApp.Asset"/> 在 <see cref="AssetService.IsEditorDirectReadAvailable"/> 成立、服务世界未处于关闭中、
    /// 但尚无 App 绑定时返回。<see cref="AssetServiceExtensions"/> 的取用族扩展方法按单一判据自动分流到
    /// <c>EditorAssetDirectRead</c>（直读 <c>AssetDatabase</c>，不建记录、不取租约），调用方无需判断播放态或初始化状态，
    /// 统一经 <c>GameApp.Asset.TryLoadAsset*</c>。本实例不承载运行时状态；其余非预览成员一律 fail-fast，
    /// 避免把「未装配服务」误当成可用后端。
    /// 标注 <see cref="ProviderExcludeAttribute"/>：仅作哨兵实例，不进入 ProviderDropdown 的可选后端清单。
    /// </remarks>
    [ProviderExclude]
    internal sealed class EditorAssetDirectReadFallback : IAssetService
    {
        internal static readonly EditorAssetDirectReadFallback Instance = new EditorAssetDirectReadFallback();

        private EditorAssetDirectReadFallback() { }

        private static InvalidOperationException NotReady() => new InvalidOperationException(
            "GameApp.Asset: 编辑器非播放态的服务世界未启动，仅支持 TryLoadAsset* 取用族直读 AssetDatabase；" +
            "租约、绑定、卸载与热更等运行期操作需先初始化服务世界。");

        bool IAssetService.IsInitialized => false;

        EAssetPlayMode IAssetService.PlayMode
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        string IAssetService.DefaultPackageName
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        string IAssetService.HostServerURL
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        string IAssetService.FallbackHostServerURL
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        EAssetLoadWayWebGL IAssetService.LoadResWayWebGL
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        bool IAssetService.UpdatableWhilePlaying => throw NotReady();

        bool IAssetService.AutoUnloadBundleWhenUnused
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        int IAssetService.DownloadingMaxNum
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        int IAssetService.FailedTryAgain
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        long IAssetService.Milliseconds
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        int IAssetService.AssetRecordCapacity
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        int IAssetService.AssetLeaseCapacity
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        int IAssetService.BindingOwnerCapacity
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        int IAssetService.BindingSlotCapacity
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        float IAssetService.IdleAssetExpireTime
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        int IAssetService.IdleAssetCapacity
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        IAssetBindingRegistry IAssetService.Bindings => throw NotReady();

        string IAssetService.ApplicableGameVersion => throw NotReady();

        int IAssetService.InternalResourceVersion => throw NotReady();

        string IAssetService.PackageVersion
        {
            get => throw NotReady();
            set => throw NotReady();
        }

        UniTask<AssetPackageInitResult> IAssetService.InitializePackageAsync(string packageName, bool needInitManifest) =>
            throw NotReady();

        UniTask<bool> IAssetService.TryInitializePackageAsync(string packageName, string hostServerURL, string fallbackHostServerURL) =>
            throw NotReady();

        string IAssetService.GetPackageVersion(string customPackageName) => throw NotReady();

        AssetPackageVersionResult IAssetService.RequestPackageVersion(bool appendTimeTicks, int timeout, string customPackageName) =>
            throw NotReady();

        void IAssetService.SetRemoteServicesUrl(string defaultHostServer, string fallbackHostServer) => throw NotReady();

        IAssetOperation IAssetService.LoadPackageManifestAsync(string packageVersion, int timeout, string customPackageName) =>
            throw NotReady();

        IAssetDownloader IAssetService.CreateAssetDownloader(string customPackageName) => throw NotReady();

        AssetClearCacheResult IAssetService.StartClearCache(EAssetClearMode clearMode, string customPackageName) =>
            throw NotReady();

        void IAssetService.ClearAllBundleFiles(string customPackageName) => throw NotReady();

        void IAssetService.OnLowMemory() => throw NotReady();

        void IAssetService.SetForceUnloadUnusedAssetsAction(Action<bool> action) => throw NotReady();

        void IAssetService.UnloadUnusedAssets() => throw NotReady();

        void IAssetService.UnloadUnusedAssets(bool force) => throw NotReady();

        void IAssetService.ForceUnloadAllAssets() => throw NotReady();

        void IAssetService.ForceUnloadUnusedAssets(bool performGCCollect) => throw NotReady();

        bool IAssetService.IsNeedDownloadFromRemote(string location, string packageName) => throw NotReady();

        long IAssetService.GetDownloadSize(string location, string packageName) => throw NotReady();

        AssetInfoEntry[] IAssetService.GetAssetInfos(string tag, string packageName) => throw NotReady();

        AssetInfoEntry[] IAssetService.GetAssetInfos(string[] tags, string packageName) => throw NotReady();

        AssetInfoEntry IAssetService.GetAssetInfo(string location, string packageName) => throw NotReady();

        EAssetHasResult IAssetService.HasAsset(string location, string packageName) => throw NotReady();

        bool IAssetService.IsLocationValid(string location, string packageName) => throw NotReady();

        bool IAssetService.TryGetLocationByGuid(string guid, out string location, string packageName) => throw NotReady();

        GameObject IAssetService.LoadGameObject(string location, Transform parent, string packageName) => throw NotReady();

        UniTask<GameObject> IAssetService.LoadGameObjectAsync(string location, Transform parent, CancellationToken cancellationToken, string packageName) =>
            throw NotReady();

        AssetSceneHandle IAssetService.LoadSceneAsync(string location, LoadSceneMode sceneMode, bool suspendLoad, uint priority, string packageName) =>
            throw NotReady();

        void IAssetService.WarmupAssetRecords(int assetCapacity, int leaseCapacity) => throw NotReady();

        AssetLeaseHandle IAssetService.AcquireDirect(AssetKey key) => throw NotReady();

        UniTask<AssetLeaseHandle> IAssetService.AcquireDirectAsync(AssetKey key, CancellationToken cancellationToken) =>
            throw NotReady();

        void IAssetService.Release(AssetLeaseHandle handle) => throw NotReady();

        AssetLease<T> IAssetService.LoadLease<T>(AssetKey key) => throw NotReady();

        AssetLease<T> IAssetService.LoadLease<T>(string location, string packageName) => throw NotReady();

        UniTask<AssetLease<T>> IAssetService.LoadLeaseAsync<T>(AssetKey key, CancellationToken cancellationToken) =>
            throw NotReady();

        UniTask<AssetLease<T>> IAssetService.LoadLeaseAsync<T>(string location, CancellationToken cancellationToken, string packageName) =>
            throw NotReady();

        bool IAssetService.TryGetLeaseAsset(AssetLeaseHandle handle, out UObject asset) => throw NotReady();

        AssetLeaseHandle IAssetService.AcquireBinding(AssetKey key) => throw NotReady();

        bool IAssetService.TryAcquireBindingCached(AssetKey key, out AssetLeaseHandle handle) => throw NotReady();

        UniTask<AssetLeaseHandle> IAssetService.AcquireBindingAsync(AssetKey key, CancellationToken cancellationToken) =>
            throw NotReady();

        UniTask<AssetLeaseHandle> IAssetService.AcquireSubAssetsBindingAsync(string location, string packageName, EAssetLeaseOption options, CancellationToken cancellationToken) =>
            throw NotReady();

        bool IAssetService.TryGetSubSpriteAsset(AssetLeaseHandle handle, string spriteName, out Sprite sprite) => throw NotReady();

        bool IAssetService.TryGetLeaseAssetId(AssetLeaseHandle handle, out int assetId) => throw NotReady();

        void IAssetService.SetLeaseOptions(AssetLeaseHandle handle, EAssetLeaseOption options) => throw NotReady();

        AssetLeaseHandle IAssetService.AcquirePrefabSourceLease(string location, string packageName) => throw NotReady();

        UniTask<AssetLeaseHandle> IAssetService.AcquirePrefabSourceLeaseAsync(string location, string packageName, CancellationToken cancellationToken) =>
            throw NotReady();

        void IAssetService.ProcessAssetMaintenance(float unscaledTime, int expireBudget, int destroySweepBudget) => throw NotReady();

        int IAssetService.ReleaseAllUnusedAssetRecords() => throw NotReady();

        void IAssetService.ForceReleaseAllAssetRecords() => throw NotReady();

        int IAssetService.GetAssetInfos(AssetInfo[] results, int startIndex, int maxCount) => throw NotReady();
    }
}
#endif
