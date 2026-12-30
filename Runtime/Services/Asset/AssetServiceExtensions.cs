using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// <see cref="IAssetService"/> 的取用族扩展：编辑器非播放态经 <c>AssetDatabase</c> 直读（不建记录、不取租约）；
    /// 运行期在传入的契约实例上取租约、读出对象后即刻归还（带 <see cref="EAssetLeaseOption.KeepAliveOnRelease"/> 保活窗口）。
    /// </summary>
    /// <remarks>
    /// <b>借用引用警示</b>：运行期 <c>TryLoadAsset*</c> 族方法内部取租约、读出对象后即刻归还，
    /// 返回的资产引用仅在 <see cref="EAssetLeaseOption.KeepAliveOnRelease"/> 保活窗口内有效；
    /// 保活窗口过后资产可能已被卸载。跨帧/长期持有请改用 <see cref="IAssetService.LoadLease{T}(string, string)"/> 并保有 <see cref="AssetLease{T}"/>。 <br />
    /// 实例可为 <c>null</c> 或编辑态直读兜底实例：<see cref="GameApp.Asset"/> 在无服务世界的编辑态返回兜底实例，
    /// 编辑器直读分支不依赖实例，运行期分支按未就绪返回 <c>false</c> / <c>null</c>。
    /// </remarks>
    public static class AssetServiceExtensions
    {
        /// <summary>【借用引用】按定位地址取资产，不把租约交给调用方；仅保活窗口内有效，长期持有请用 LoadLease。</summary>
        public static bool TryLoadAsset<T>(this IAssetService asset, string location, out T result, string packageName = "")
            where T : UObject
        {
            result = null;
            if (string.IsNullOrEmpty(location))
            {
                return false;
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                return EditorAssetDirectRead.ResolveAssetPath(location, packageName, out string assetPath)
                    && EditorAssetDirectRead.LoadByPath(assetPath, out result);
            }
#endif

            if (asset == null || !asset.IsInitialized)
            {
                return false;
            }

            using AssetLease<T> lease = asset.LoadLease<T>(location, packageName);
            asset.SetLeaseOptions(lease.Handle, EAssetLeaseOption.KeepAliveOnRelease);
            result = lease.Asset;
            return result != null;
        }

        /// <summary>【借用引用】按定位地址取指定类型资产（非泛型形态，供持有 <see cref="Type"/> 的编辑器预览使用）；仅保活窗口内有效。</summary>
        public static bool TryLoadAsset(this IAssetService asset, string location, Type assetType, out UObject result, string packageName = "")
        {
            result = null;
            if (string.IsNullOrEmpty(location) || assetType == null)
            {
                return false;
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                if (!EditorAssetDirectRead.ResolveAssetPath(location, packageName, out string assetPath))
                {
                    return false;
                }

                result = UnityEditor.AssetDatabase.LoadAssetAtPath(assetPath, assetType);
                return result != null;
            }
#endif

            if (asset == null || !asset.IsInitialized)
            {
                return false;
            }

            using AssetLease<UObject> lease = asset.LoadLease<UObject>(location, packageName);
            asset.SetLeaseOptions(lease.Handle, EAssetLeaseOption.KeepAliveOnRelease);
            UObject loaded = lease.Asset;
            if (loaded == null || !assetType.IsInstanceOfType(loaded))
            {
                return false;
            }

            result = loaded;
            return true;
        }

        /// <summary>【借用引用】按定位地址取资产的异步版；仅保活窗口内有效，长期持有请用 LoadLeaseAsync。</summary>
        public static async UniTask<T> TryLoadAssetAsync<T>(this IAssetService asset, string location,
            CancellationToken cancellationToken = default, string packageName = "") where T : UObject
        {
            if (string.IsNullOrEmpty(location))
            {
                return null;
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                if (!EditorAssetDirectRead.ResolveAssetPath(location, packageName, out string assetPath))
                {
                    return null;
                }

                return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(assetPath);
            }
#endif

            if (asset == null || !asset.IsInitialized)
            {
                return null;
            }

            using AssetLease<T> lease = await asset.LoadLeaseAsync<T>(location, cancellationToken, packageName);
            asset.SetLeaseOptions(lease.Handle, EAssetLeaseOption.KeepAliveOnRelease);
            return lease.Asset;
        }

        /// <summary>按资源 GUID 直接取资产（编辑器预览安全入口；播放/运行时经定位地址走运行时管线）。</summary>
        public static bool TryLoadAssetByGuid<T>(this IAssetService asset, string guid, out T result, string packageName = "")
            where T : UObject
        {
            result = null;
            if (string.IsNullOrEmpty(guid))
            {
                return false;
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                string assetPath = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                return EditorAssetDirectRead.LoadByPath(assetPath, out result);
            }
#endif

            if (asset != null && asset.IsInitialized && asset.TryGetLocationByGuid(guid, out string location, packageName))
            {
                return asset.TryLoadAsset(location, out result, packageName);
            }

            return false;
        }

        /// <summary>按资源 GUID 直接取指定类型资产（非泛型形态）。</summary>
        public static bool TryLoadAssetByGuid(this IAssetService asset, string guid, Type assetType, out UObject result, string packageName = "")
        {
            result = null;
            if (string.IsNullOrEmpty(guid) || assetType == null)
            {
                return false;
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                string assetPath = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(assetPath))
                {
                    return false;
                }

                result = UnityEditor.AssetDatabase.LoadAssetAtPath(assetPath, assetType);
                return result != null;
            }
#endif

            if (asset != null && asset.IsInitialized && asset.TryGetLocationByGuid(guid, out string location, packageName))
            {
                return asset.TryLoadAsset(location, assetType, out result, packageName);
            }

            return false;
        }

        /// <summary>按资源 GUID 取子资产（按名匹配；编辑器 LoadAllAssetsAtPath，运行时经主资产按名解析）。</summary>
        public static bool TryLoadAssetByGuid<T>(this IAssetService asset, string guid, string assetName, out T result, string packageName = "")
            where T : UObject
        {
            result = null;
            if (string.IsNullOrEmpty(guid))
            {
                return false;
            }

            if (string.IsNullOrEmpty(assetName))
            {
                return asset.TryLoadAssetByGuid(guid, out result, packageName);
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                string assetPath = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                return EditorAssetDirectRead.FindSubAsset(assetPath, assetName, out result);
            }
#endif

            if (asset != null && asset.IsInitialized && asset.TryGetLocationByGuid(guid, out string location, packageName))
            {
                return asset.TryLoadAssetByName(location, assetName, out result, packageName);
            }

            return false;
        }

        /// <summary>【借用引用】按定位地址取指定名称的子资产（图集子精灵等）；仅保活窗口内有效，长期持有请用 LoadLease。</summary>
        public static bool TryLoadAssetByName<T>(this IAssetService asset, string location, string assetName, out T result, string packageName = "")
            where T : UObject
        {
            result = null;
            if (string.IsNullOrEmpty(location))
            {
                return false;
            }

            if (string.IsNullOrEmpty(assetName))
            {
                return asset.TryLoadAsset(location, out result, packageName);
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                if (!EditorAssetDirectRead.ResolveAssetPath(location, packageName, out string assetPath))
                {
                    return false;
                }

                return EditorAssetDirectRead.FindSubAsset(assetPath, assetName, out result);
            }
#endif

            if (asset != null && asset.IsInitialized && asset.TryLoadAsset(location, out UObject main, packageName))
            {
                if (main is UnityEngine.U2D.SpriteAtlas atlas && typeof(T) == typeof(Sprite))
                {
                    Sprite sprite = atlas.GetSprite(assetName);
                    if (sprite != null && sprite is T typed)
                    {
                        result = typed;
                        return true;
                    }

                    return false;
                }

                if (main is T direct && string.Equals(direct.name, assetName, StringComparison.Ordinal))
                {
                    result = direct;
                    return true;
                }
            }

            return false;
        }

        /// <summary>【借用引用】按定位地址取指定名称子资产的异步版；仅保活窗口内有效，长期持有请用 LoadLeaseAsync。</summary>
        public static async UniTask<T> TryLoadAssetByNameAsync<T>(this IAssetService asset, string location, string assetName,
            CancellationToken cancellationToken = default, string packageName = "") where T : UObject
        {
            if (string.IsNullOrEmpty(location))
            {
                return null;
            }

            if (string.IsNullOrEmpty(assetName))
            {
                return await asset.TryLoadAssetAsync<T>(location, cancellationToken, packageName);
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                asset.TryLoadAssetByName(location, assetName, out T editorAsset, packageName);
                return editorAsset;
            }
#endif

            if (asset != null && asset.IsInitialized)
            {
                UObject main = await asset.TryLoadAssetAsync<UObject>(location, cancellationToken, packageName);
                if (main == null)
                {
                    return null;
                }

                if (main is UnityEngine.U2D.SpriteAtlas atlas && typeof(T) == typeof(Sprite))
                {
                    return atlas.GetSprite(assetName) as T;
                }

                if (main is T direct && string.Equals(direct.name, assetName, StringComparison.Ordinal))
                {
                    return direct;
                }
            }

            return null;
        }

        /// <summary>按资源 GUID 取资产路径（编辑器预览入口）。</summary>
        public static bool TryGetAssetPathFromGuid(this IAssetService asset, string guid, out string assetPath)
        {
            assetPath = null;
            if (string.IsNullOrEmpty(guid))
            {
                return false;
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                string editorPath = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(editorPath))
                {
                    return false;
                }

                assetPath = editorPath;
                return true;
            }
#endif

            return false;
        }

        /// <summary>按资源 GUID 解析定位地址：运行期经后端清单解析，编辑器非播放态经收集器地址索引解析。</summary>
        public static bool TryGetLocationFromGuid(this IAssetService asset, string guid, out string location, string packageName = "")
        {
            location = null;
            if (string.IsNullOrEmpty(guid))
            {
                return false;
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                return EditorAssetDirectRead.TryGetLocationByGuid(guid, packageName, out location);
            }
#endif

            if (asset != null && asset.IsInitialized)
            {
                return asset.TryGetLocationByGuid(guid, out location, packageName);
            }

            return false;
        }
    }
}
