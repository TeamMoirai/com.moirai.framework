#if UNITY_EDITOR
using System.Collections.Generic;

namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// 编辑态资源地址索引内部接缝：由编辑器侧按 YooAsset 收集器配置实现并登记到 <see cref="AssetService"/>。
    /// </summary>
    /// <remarks>
    /// 仅编辑器编译；解析结果供 <see cref="AssetService"/> 的编辑直读分支使用，运行期不参与任何路径。 <br />
    /// 地址/定位与 GUID 的映射按资源包分表：可寻址包用寻址地址，非可寻址包沿用资产路径（与运行时清单口径一致）。
    /// </remarks>
    internal interface IAssetEditorAddressIndex
    {
        /// <summary>
        /// 按包把定位地址解析为资源 GUID。
        /// </summary>
        /// <param name="location">定位地址（可寻址包为寻址地址；非可寻址包为资产路径）。</param>
        /// <param name="packageName">资源包名称；空串使用默认资源包。</param>
        /// <param name="guid">解析出的资源 GUID。</param>
        /// <returns>命中返回 <c>true</c>。</returns>
        bool TryGetGuidByLocation(string location, string packageName, out string guid);

        /// <summary>
        /// 按包把资源 GUID 解析为定位地址。
        /// </summary>
        /// <param name="guid">资源 GUID。</param>
        /// <param name="packageName">资源包名称；空串使用默认资源包。</param>
        /// <param name="location">解析出的定位地址。</param>
        /// <returns>命中返回 <c>true</c>。</returns>
        bool TryGetLocationByGuid(string guid, string packageName, out string location);
    }
}
#endif
