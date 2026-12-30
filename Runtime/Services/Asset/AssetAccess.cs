using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// 公开的资源取用入口：运行期经当前绑定的 <see cref="IAssetService"/> 走租约管线；
    /// 编辑器非播放态直读 <c>AssetDatabase</c>，不要求服务世界已启动（供模板、编辑器工具与预览使用）。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="GameApp.Asset"/> 的区别：本入口在服务未就绪时不抛异常；编辑态直读与运行期语义由
    /// <see cref="AssetService.IsEditorDirectReadAvailable"/> 统一判定。运行期取不到返回 <c>false</c>/<c>null</c>。 <br />
    /// <b>借用引用警示</b>：运行期 <c>TryLoad*</c> 族方法不把租约交给调用方，返回对象仅在
    /// <see cref="EAssetLeaseOption.KeepAliveOnRelease"/> 保活窗口内有效；需跨帧/长期持有请改用 <see cref="IAssetService.LoadLease{T}(string, string)"/>。
    /// </remarks>
    public static class AssetAccess
    {
        /// <summary>按定位地址/完整资产路径取资产，不把租约交给调用方。</summary>
        public static bool TryLoad<T>(string location, out T asset, string packageName = "") where T : UObject
        {
            if (GameApp.TryGet<IAssetService>(out IAssetService service))
            {
                return service.TryLoadAsset(location, out asset, packageName);
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                asset = null;
                return EditorAssetDirectRead.ResolveAssetPath(location, packageName, out string path)
                    && EditorAssetDirectRead.LoadByPath(path, out asset);
            }
#endif

            asset = null;
            return false;
        }

        /// <summary>按定位地址/完整资产路径取指定类型资产（非泛型形态）。</summary>
        public static bool TryLoad(string location, Type assetType, out UObject asset, string packageName = "")
        {
            if (GameApp.TryGet<IAssetService>(out IAssetService service))
            {
                return service.TryLoadAsset(location, assetType, out asset, packageName);
            }

#if UNITY_EDITOR
            if (assetType != null && AssetService.IsEditorDirectReadAvailable
                && EditorAssetDirectRead.ResolveAssetPath(location, packageName, out string path))
            {
                asset = UnityEditor.AssetDatabase.LoadAssetAtPath(path, assetType);
                return asset != null;
            }
#endif

            asset = null;
            return false;
        }

        /// <summary><see cref="TryLoad{T}(string, out T, string)"/> 的异步版。</summary>
        public static async UniTask<T> TryLoadAsync<T>(string location, CancellationToken cancellationToken = default,
            string packageName = "") where T : UObject
        {
            if (GameApp.TryGet<IAssetService>(out IAssetService service))
            {
                return await service.TryLoadAssetAsync<T>(location, cancellationToken, packageName);
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable
                && EditorAssetDirectRead.ResolveAssetPath(location, packageName, out string path))
            {
                return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
            }
#endif

            return null;
        }

        /// <summary>按定位地址取指定名称的子资产（图集子精灵等）。</summary>
        public static bool TryLoadByName<T>(string location, string assetName, out T asset, string packageName = "")
            where T : UObject
        {
            if (GameApp.TryGet<IAssetService>(out IAssetService service))
            {
                return service.TryLoadAssetByName(location, assetName, out asset, packageName);
            }

#if UNITY_EDITOR
            if (AssetService.IsEditorDirectReadAvailable)
            {
                asset = null;
                return EditorAssetDirectRead.ResolveAssetPath(location, packageName, out string path)
                    && EditorAssetDirectRead.FindSubAsset(path, assetName, out asset);
            }
#endif

            asset = null;
            return false;
        }

        /// <summary><see cref="TryLoadByName{T}(string, string, out T, string)"/> 的异步版。</summary>
        public static async UniTask<T> TryLoadByNameAsync<T>(string location, string assetName,
            CancellationToken cancellationToken = default, string packageName = "") where T : UObject
        {
            if (GameApp.TryGet<IAssetService>(out IAssetService service))
            {
                return await service.TryLoadAssetByNameAsync<T>(location, assetName, cancellationToken, packageName);
            }

#if UNITY_EDITOR
            if (TryLoadByName(location, assetName, out T editorAsset, packageName))
            {
                return editorAsset;
            }
#endif

            return null;
        }
    }
}
