namespace Moirai.Atropos
{
    /// <summary>
    /// 帧时间线回放的参与者：向 <see cref="ReplayTimeline"/> 供出可快照的状态与每步输入。
    /// </summary>
    /// <remarks>
    /// 状态与输入对象由参与者自管类型，时间线只做透传；同一线程内使用。 <br />
    /// <see cref="RestoreState"/> 传入的对象恒为 <see cref="CaptureState"/> 自己交出的实例，可直接引用还原。 <br />
    /// 确定性前提：相同状态 + 相同输入 + 相同步长必须模拟出相同状态——随机数与外部时变读数不满足时回放会漂移。
    /// </remarks>
    public interface IReplayParticipant
    {
        /// <summary>捕获当前完整状态（录制时入快照，寻址回卷时还原）。</summary>
        object CaptureState();

        /// <summary>还原到捕获的状态。</summary>
        void RestoreState(object state);

        /// <summary>捕获本步的输入（每步录制一次，回放时按步喂回）。</summary>
        object CaptureInput();

        /// <summary>应用某一步的录制输入。</summary>
        void ApplyInput(object input, int step);
    }
}
