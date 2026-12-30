namespace Moirai.Atropos.Timer
{
    /// <summary>
    /// 计时器调试标志位。
    /// </summary>
    public static class TimerDebugFlags
    {
        public const byte RUNNING = 1 << 0;
        public const byte LOOP = 1 << 1;
        public const byte UNSCALED = 1 << 2;
    }
}