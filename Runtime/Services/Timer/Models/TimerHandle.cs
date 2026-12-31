using System;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Timer
{
    /// <summary>
    /// 计时器句柄：由泳道内槽位索引、槽位代次与泳道号共同标识一次计时器注册。
    /// </summary>
    /// <remarks>
    /// 纯值类型，不持有服务或引擎引用；槽位复用时代次自增，旧句柄因代次不符自动失效（防 ABA）。
    /// 泳道号参与身份判定，使时间轮与帧计时两条泳道的句柄命名空间互不重叠。
    /// </remarks>
    public readonly struct TimerHandle : IEquatable<TimerHandle>
    {
        /// <summary>无效句柄：所有字段为零，<see cref="IsValid"/> 为 <c>false</c>。</summary>
        public static readonly TimerHandle Invalid = default;

        /// <summary>泳道内槽位索引；无效句柄为 -1。</summary>
        public readonly int Index;

        /// <summary>槽位代次；无效句柄为 0。</summary>
        public readonly uint Generation;

        /// <summary>泳道号；参与句柄身份判定，不作为公开字段暴露，仅随 <see cref="ToString"/> 诊断输出体现。</summary>
        internal readonly byte Lane;

        internal TimerHandle(int index, uint generation, byte lane)
        {
            Index = index;
            Generation = generation;
            Lane = lane;
        }

        /// <summary>句柄是否具有非负槽位索引与非零代次。</summary>
        public bool IsValid => Index >= 0 && Generation != 0;

        /// <summary>比较索引、代次与泳道号是否全部相同。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(TimerHandle other) =>
            Index == other.Index && Generation == other.Generation && Lane == other.Lane;

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is TimerHandle other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => HashCode.Combine(Index, Generation, Lane);

        public static bool operator ==(TimerHandle left, TimerHandle right) => left.Equals(right);

        public static bool operator !=(TimerHandle left, TimerHandle right) => !left.Equals(right);

        /// <inheritdoc />
        public override string ToString() => IsValid
            ? $"TimerHandle(index={Index}, gen={Generation}, lane={Lane})"
            : "TimerHandle.Invalid";
    }
}
