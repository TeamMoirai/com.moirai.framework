using UnityEngine;
using YooAsset;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// YooAsset 后端的记录内核宿主面：三个原生句柄算子的后端实现；懒建、接线与转发全在 <see cref="AssetBackendBase"/>。
    /// </summary>
    partial class YooAssetBackend
    {
        #region 原生句柄算子 [NATIVE HANDLE OPERATORS]

        /// <inheritdoc />
        protected override bool IsHandleValid(object handle)
        {
            return handle is HandleBase { IsValid: true };
        }

        /// <inheritdoc />
        protected override void DisposeHandle(object handle)
        {
            if (handle is HandleBase { IsValid: true } valid)
            {
                valid.Dispose();
            }
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override Sprite GetSubSprite(object handle, string spriteName)
        {
            return (handle as SubAssetsHandle)?.GetSubAssetObject<Sprite>(spriteName);
        }

        #endregion
    }
}
