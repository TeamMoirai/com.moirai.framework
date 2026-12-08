namespace Moirai.Atropos
{
    /// <summary>
    /// 帧驱动的推进方式。
    /// </summary>
    public enum EDriveMode : byte
    {
        /// <summary>环境泵按 PlayerLoop 时机（编辑态为编辑器更新）自动推进。</summary>
        Auto,

        /// <summary>环境泵空转，由 <see cref="GameApp.StepFrame"/> 逐帧推进。</summary>
        Manual
    }
}
