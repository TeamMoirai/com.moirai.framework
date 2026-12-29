#if UNITY_EDITOR
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// 编辑态直读的实现支撑：持有编辑器登记的资源地址索引，并按 GUID/资产路径直读 <c>AssetDatabase</c>。
    /// </summary>
    /// <remarks>
    /// 仅编辑器编译；门面 <see cref="AssetService"/> 只保留判定与转发入口，不持有可变静态字段（门面静态字段守卫）。 <br />
    /// 编辑态直读只看 <c>AssetDatabase</c>，不建运行时记录、不取租约。
    /// </remarks>
    internal static class EditorAssetDirectRead
    {
        private static IAssetEditorAddressIndex s_AddressIndex;

        /// <summary>
        /// 登记编辑器侧提供的地址索引。
        /// </summary>
        /// <param name="index">地址索引实例。</param>
        internal static void Register(IAssetEditorAddressIndex index)
        {
            s_AddressIndex = index;
        }

        /// <summary>
        /// 经地址索引按包把 GUID 解析为定位地址。
        /// </summary>
        /// <param name="guid">资源 GUID。</param>
        /// <param name="packageName">资源包名称；空串使用默认资源包。</param>
        /// <param name="location">解析出的定位地址。</param>
        /// <returns>命中返回 <c>true</c>。</returns>
        internal static bool TryGetLocationByGuid(string guid, string packageName, out string location)
        {
            location = null;
            return s_AddressIndex != null && s_AddressIndex.TryGetLocationByGuid(guid, packageName, out location);
        }

        /// <summary>
        /// 把定位地址解析为资产路径：完整资产路径直通，否则经地址索引按包换 GUID 再取路径。
        /// </summary>
        /// <param name="location">资源定位地址或完整资产路径。</param>
        /// <param name="packageName">资源包名称；空串使用默认资源包。</param>
        /// <param name="assetPath">解析出的资产路径。</param>
        /// <returns>解析成功返回 <c>true</c>。</returns>
        internal static bool ResolveAssetPath(string location, string packageName, out string assetPath)
        {
            assetPath = null;
            if (string.IsNullOrEmpty(location))
            {
                return false;
            }

            // 完整资产路径直通（配置表 location 兼容）
            if (location.StartsWith("Assets/", System.StringComparison.OrdinalIgnoreCase)
                || location.StartsWith("Packages/", System.StringComparison.OrdinalIgnoreCase))
            {
                assetPath = location;
                return true;
            }

            if (s_AddressIndex != null
                && s_AddressIndex.TryGetGuidByLocation(location, packageName, out string guid))
            {
                string resolvedPath = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(resolvedPath))
                {
                    return false;
                }

                assetPath = resolvedPath;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 按资产路径直读主资产。
        /// </summary>
        /// <typeparam name="T">资产类型。</typeparam>
        /// <param name="assetPath">资产路径。</param>
        /// <param name="asset">取到的资产；失败为 <c>null</c>。</param>
        /// <returns>取到返回 <c>true</c>。</returns>
        internal static bool LoadByPath<T>(string assetPath, out T asset) where T : UObject
        {
            asset = string.IsNullOrEmpty(assetPath) ? null : UnityEditor.AssetDatabase.LoadAssetAtPath<T>(assetPath);
            return asset != null;
        }

        /// <summary>
        /// 按资产路径直读命名子资产：优先按 <c>LoadAllAssetsAtPath</c> 匹配名称，图集再回退 <c>GetSprite</c>。
        /// </summary>
        /// <typeparam name="T">子资产类型。</typeparam>
        /// <param name="assetPath">资产路径。</param>
        /// <param name="assetName">子资产名称。</param>
        /// <param name="asset">取到的子资产；失败为 <c>null</c>。</param>
        /// <returns>取到返回 <c>true</c>。</returns>
        internal static bool FindSubAsset<T>(string assetPath, string assetName, out T asset) where T : UObject
        {
            asset = null;
            if (string.IsNullOrEmpty(assetPath) || string.IsNullOrEmpty(assetName))
            {
                return false;
            }

            UObject[] assets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(assetPath);
            if (assets != null)
            {
                for (int i = 0; i < assets.Length; i++)
                {
                    if (assets[i] is T typed && string.Equals(typed.name, assetName, System.StringComparison.Ordinal))
                    {
                        asset = typed;
                        return true;
                    }
                }
            }

            if (UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.U2D.SpriteAtlas>(assetPath) is UnityEngine.U2D.SpriteAtlas atlas)
            {
                Sprite sprite = atlas.GetSprite(assetName);
                if (sprite != null && sprite is T typed)
                {
                    asset = typed;
                    return true;
                }
            }

            return false;
        }
    }
}
#endif
