using System;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音量过渡目标：判别式纯值键，统一声部与总线（Master/音轨）过渡的登记与派发。
    /// </summary>
    /// <remarks>
    /// 纯值类型，不持有服务或声部引用；无关载荷由工厂归一化（声部目标音轨为默认值，总线目标声部为 <see cref="AudioHandle.Invalid"/>）。 <br />
    /// 相等性按判别式与对应载荷判定；<see cref="GetHashCode"/> 组合全部字段，归一化保证相等目标哈希一致。
    /// </remarks>
    internal readonly struct AudioFadeTarget : IEquatable<AudioFadeTarget>
    {
        /// <summary>目标判别式。</summary>
        public readonly EAudioFadeTargetKind Kind;

        /// <summary>声部句柄（仅 <see cref="EAudioFadeTargetKind.Voice"/> 有效）。</summary>
        public readonly AudioHandle Voice;

        /// <summary>音轨（仅 <see cref="EAudioFadeTargetKind.Track"/> 有效）。</summary>
        public readonly EAudioTrack Track;

        private AudioFadeTarget(EAudioFadeTargetKind kind, AudioHandle voice, EAudioTrack track)
        {
            Kind = kind;
            Voice = voice;
            Track = track;
        }

        /// <summary>Master 总线目标。</summary>
        public static AudioFadeTarget Master =>
            new AudioFadeTarget(EAudioFadeTargetKind.Master, AudioHandle.Invalid, default);

        /// <summary>声部目标。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AudioFadeTarget ForVoice(AudioHandle voice) =>
            new AudioFadeTarget(EAudioFadeTargetKind.Voice, voice, default);

        /// <summary>音轨总线目标。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AudioFadeTarget ForTrack(EAudioTrack track) =>
            new AudioFadeTarget(EAudioFadeTargetKind.Track, AudioHandle.Invalid, track);

        /// <summary>比较判别式与对应载荷是否全部相同。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(AudioFadeTarget other) =>
            Kind == other.Kind &&
            (Kind == EAudioFadeTargetKind.Voice ? Voice == other.Voice :
             Kind == EAudioFadeTargetKind.Track ? Track == other.Track : true);

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is AudioFadeTarget other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => HashCode.Combine(Kind, Voice, Track);

        public static bool operator ==(AudioFadeTarget left, AudioFadeTarget right) => left.Equals(right);

        public static bool operator !=(AudioFadeTarget left, AudioFadeTarget right) => !left.Equals(right);

        /// <inheritdoc />
        public override string ToString() => Kind switch
        {
            EAudioFadeTargetKind.Voice => $"AudioFadeTarget.Voice({Voice})",
            EAudioFadeTargetKind.Track => $"AudioFadeTarget.Track({Track})",
            _ => "AudioFadeTarget.Master",
        };
    }
}
