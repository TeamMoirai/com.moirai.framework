using System;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Scene
{
    /// <summary>
    /// 场景操作句柄：由单调操作编号与槽位代次共同标识一次场景加载操作。
    /// </summary>
    /// <remarks>
    /// 纯值类型，不持有服务或资源句柄引用；加载一经发起不可中止，句柄仅提供查询与解除挂起、卸载等控制能力，
    /// 不提供 Cancel。操作结束（完成 / 失败 / 卸载 / 关停）时代次自增，旧句柄自动失效（防 ABA）。
    /// </remarks>
    public readonly struct SceneHandle : IEquatable<SceneHandle>
    {
        /// <summary>无效句柄：所有字段为零，<see cref="IsValid"/> 为 <c>false</c>。</summary>
        public static readonly SceneHandle Invalid = default;

        /// <summary>操作编号；无效句柄为 0。</summary>
        public readonly int Id;

        /// <summary>槽位代次；无效句柄为 0。</summary>
        public readonly uint Generation;

        internal SceneHandle(int id, uint generation)
        {
            Id = id;
            Generation = generation;
        }

        /// <summary>句柄是否具有正数编号与非零代次。</summary>
        public bool IsValid => Id > 0 && Generation != 0;

        /// <summary>比较编号与代次是否全部相同。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(SceneHandle other) => Id == other.Id && Generation == other.Generation;

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is SceneHandle other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => HashCode.Combine(Id, Generation);

        public static bool operator ==(SceneHandle left, SceneHandle right) => left.Equals(right);

        public static bool operator !=(SceneHandle left, SceneHandle right) => !left.Equals(right);

        /// <inheritdoc />
        public override string ToString() => IsValid
            ? $"SceneHandle(id={Id}, gen={Generation})"
            : "SceneHandle.Invalid";
    }
}
