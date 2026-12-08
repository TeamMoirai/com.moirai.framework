namespace Moirai.Atropos
{
    /// <summary>
    /// 帧时间线的工作阶段。
    /// </summary>
    public enum EReplayState : byte
    {
        /// <summary>未持有录制数据，只能注册参与者。</summary>
        Idle,

        /// <summary>录制中：<see cref="ReplayTimeline.RecordStep"/> 逐步推进并留快照。</summary>
        Recording,

        /// <summary>播放中：<see cref="ReplayTimeline.Advance"/> 按播放速度推进。</summary>
        Playing,

        /// <summary>暂停：可寻址，等待播放。</summary>
        Paused,
    }
}
