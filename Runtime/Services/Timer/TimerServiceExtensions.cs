using System;

namespace Moirai.Atropos.Timer
{
    /// <summary>
    /// <see cref="ITimerService"/> 的便捷重载扩展。
    /// </summary>
    public static class TimerServiceExtensions
    {
        /// <summary>
        /// 延迟并每帧上报进度（0..1），无完成回调。
        /// </summary>
        /// <param name="timer">计时器服务。</param>
        /// <param name="delaySeconds">延迟秒数。</param>
        /// <param name="onUpdate">进度回调（0..1）。</param>
        /// <param name="isLooped">是否循环。</param>
        /// <param name="ignoreTimeScale">是否忽略时间缩放。</param>
        /// <param name="phase">触发阶段。</param>
        /// <returns>计时器句柄；无效时为 <see cref="TimerHandle.Invalid"/>。</returns>
        public static TimerHandle Delay(this ITimerService timer, float delaySeconds, Action<float> onUpdate,
            bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update)
            => timer.Delay(delaySeconds, (Action)null, onUpdate, isLooped, ignoreTimeScale, phase);
    }
}
