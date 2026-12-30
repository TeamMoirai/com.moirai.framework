namespace Moirai.Atropos.Timer
{
    /// <summary>
    /// 计时器调试信息。
    /// </summary>
    public struct TimerDebugInfo
    {
        public TimerHandle TimerHandle;
        public float LeftTime;
        public float Duration;
        public float Age;
        public byte Flags;
    }
}