using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Moirai.Atropos.ConfigTable
{
    /// <summary>
    /// 配置表的图标能力：按配置 ID 从图集取精灵。
    /// </summary>
    public interface IConfigTableSpriteCapability
    {
        /// <summary>
        /// 根据 ID 从配置表加载图标。
        /// </summary>
        /// <param name="id">配置 ID。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>取到的精灵；ID 无效或图集取不到时为 <c>null</c>。</returns>
        UniTask<Sprite> LoadSpriteByID(string id, CancellationToken cancellationToken);
    }
}
