using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// <see cref="IAssetService"/> 的便捷加载扩展：委托 <see cref="AssetService"/> 的编辑直读与 GUID 入口。
    /// </summary>
    public static class AssetServiceExtensions
    {
        /// <summary>按定位地址取资产，不把租约交给调用方。</summary>
        public static bool TryLoadAsset<T>(this IAssetService asset, string location, out T result, string packageName = "")
            where T : UObject
            => AssetService.TryLoadAsset(location, out result, packageName);

        /// <summary>按定位地址取指定类型资产。</summary>
        public static bool TryLoadAsset(this IAssetService asset, string location, Type assetType, out UObject result, string packageName = "")
            => AssetService.TryLoadAsset(location, assetType, out result, packageName);

        /// <summary>按定位地址取资产的异步版。</summary>
        public static UniTask<T> TryLoadAssetAsync<T>(this IAssetService asset, string location,
            CancellationToken cancellationToken = default, string packageName = "") where T : UObject
            => AssetService.TryLoadAssetAsync<T>(location, cancellationToken, packageName);

        /// <summary>按资源 GUID 直接取资产。</summary>
        public static bool TryLoadAssetByGuid<T>(this IAssetService asset, string guid, out T result, string packageName = "")
            where T : UObject
            => AssetService.TryLoadAssetByGuid(guid, out result, packageName);

        /// <summary>按资源 GUID 直接取指定类型资产。</summary>
        public static bool TryLoadAssetByGuid(this IAssetService asset, string guid, Type assetType, out UObject result, string packageName = "")
            => AssetService.TryLoadAssetByGuid(guid, assetType, out result, packageName);

        /// <summary>按资源 GUID 取子资产。</summary>
        public static bool TryLoadAssetByGuid<T>(this IAssetService asset, string guid, string assetName, out T result, string packageName = "")
            where T : UObject
            => AssetService.TryLoadAssetByGuid(guid, assetName, out result, packageName);

        /// <summary>按定位地址取指定名称的子资产。</summary>
        public static bool TryLoadAssetByName<T>(this IAssetService asset, string location, string assetName, out T result, string packageName = "")
            where T : UObject
            => AssetService.TryLoadAssetByName(location, assetName, out result, packageName);

        /// <summary>按定位地址取指定名称子资产的异步版。</summary>
        public static UniTask<T> TryLoadAssetByNameAsync<T>(this IAssetService asset, string location, string assetName,
            CancellationToken cancellationToken = default, string packageName = "") where T : UObject
            => AssetService.TryLoadAssetByNameAsync<T>(location, assetName, cancellationToken, packageName);

        /// <summary>按资源 GUID 取资产路径（编辑器预览入口）。</summary>
        public static bool TryGetAssetPathFromGuid(this IAssetService asset, string guid, out string assetPath)
            => AssetService.TryGetAssetPathFromGuid(guid, out assetPath);

        /// <summary>按资源 GUID 解析定位地址。</summary>
        public static bool TryGetLocationFromGuid(this IAssetService asset, string guid, out string location, string packageName = "")
            => AssetService.TryGetLocationFromGuid(guid, out location, packageName);
    }
}
