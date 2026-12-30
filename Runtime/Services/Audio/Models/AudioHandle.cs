using System;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音频声部句柄：由声部槽位索引与全局单调代次共同标识一次声部绑定。
    /// </summary>
    /// <remarks>
    /// 纯值类型，不持有服务或声部引用；槽位复用时代次自增，旧句柄自动失效（防 ABA）。
    /// 与 <see cref="Moirai.Atropos.Timer.TimerHandle"/> 同为独立值类型，避免计时器句柄与音频句柄互相误传。
    /// </remarks>
    public readonly struct AudioHandle : IEquatable<AudioHandle>
    {
        private const int SlotBits = 20;
        private const ulong SlotMask = (1UL << SlotBits) - 1UL;

        /// <summary>无效句柄：所有字段为零，<see cref="IsValid"/> 为 <c>false</c>。</summary>
        public static readonly AudioHandle Invalid = default;

        /// <summary>声部槽位索引；无效句柄为 -1。</summary>
        public readonly int Index;

        /// <summary>全局代次；无效句柄为 0。</summary>
        public readonly uint Generation;

        internal AudioHandle(int index, uint generation)
        {
            Index = index;
            Generation = generation;
        }

        /// <summary>句柄是否具有非负槽位索引与非零代次。</summary>
        public bool IsValid => Index >= 0 && Generation != 0;

        /// <summary>比较索引与代次是否全部相同。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(AudioHandle other) => Index == other.Index && Generation == other.Generation;

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is AudioHandle other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => HashCode.Combine(Index, Generation);

        public static bool operator ==(AudioHandle left, AudioHandle right) => left.Equals(right);

        public static bool operator !=(AudioHandle left, AudioHandle right) => !left.Equals(right);

        /// <inheritdoc />
        public override string ToString() => IsValid
            ? $"AudioHandle(index={Index}, gen={Generation})"
            : "AudioHandle.Invalid";

        // 与 AudioFadeScheduler 内部 ulong 过渡键的边界转换；总线伪句柄占高 32 位 0xFFFFFFFF，与真实句柄不碰撞。
        internal ulong ToPacked() => IsValid ? ((ulong)Generation << SlotBits) | (uint)(Index + 1) : 0UL;

        internal static AudioHandle FromPacked(ulong packed) => packed == 0UL
            ? Invalid
            : new AudioHandle((int)(packed & SlotMask) - 1, (uint)(packed >> SlotBits));
    }
}
