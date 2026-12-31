namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音量过渡目标的判别式：声部、Master 总线或音轨总线。
    /// </summary>
    internal enum EAudioFadeTargetKind : byte
    {
        /// <summary>声部（按 <see cref="AudioHandle"/> 定位）。</summary>
        Voice = 0,

        /// <summary>Master 总线。</summary>
        Master = 1,

        /// <summary>音轨总线（按 <see cref="EAudioTrack"/> 定位）。</summary>
        Track = 2,
    }
}