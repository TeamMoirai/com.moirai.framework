using System.Threading;
using Cysharp.Threading.Tasks;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Timer
{
    /// <summary>
    /// <see cref="TimerHandle"/> 计时器句柄扩展。
    /// </summary>
    /// <remarks>
    /// 句柄操作与清理路径（<c>DelayTask.Reset</c>、池化对象 <c>Dispose</c> 取消句柄等）在服务未就绪或关停期仍会被调用：
    /// 经 <see cref="GameApp.TryGet{T}(out T)"/> 容错，未就绪时写操作空操作、读操作返回已完成/默认值，不抛 <see cref="InvalidOperationException"/>。
    /// </remarks>
    public static class TimerHandleExtensions
    {
        /// <summary>
        /// 取消计时器。
        /// </summary>
        public static void Cancel(this TimerHandle timerHandle)
        {
            if (timerHandle.IsValid && GameApp.TryGet<ITimerService>(out ITimerService timer)) timer.Cancel(timerHandle);
        }

        /// <summary>
        /// 句柄是否已结束（服务未就绪按已结束处理）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsDone(this TimerHandle timerHandle) =>
            !GameApp.TryGet<ITimerService>(out ITimerService timer) || timer.IsDone(timerHandle);

        /// <summary>
        /// 剩余秒数（帧计时器返回 0；服务未就绪返回 0）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetLeftTime(this TimerHandle timerHandle) =>
            GameApp.TryGet<ITimerService>(out ITimerService timer) ? timer.GetLeftTime(timerHandle) : 0f;

        /// <summary>
        /// 剩余帧数（时间计时器返回 0；服务未就绪返回 0）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int GetLeftFrames(this TimerHandle timerHandle) =>
            GameApp.TryGet<ITimerService>(out ITimerService timer) ? timer.GetLeftFrames(timerHandle) : 0;

        /// <summary>
        /// 暂停。
        /// </summary>
        public static void Pause(this TimerHandle timerHandle)
        {
            if (timerHandle.IsValid && GameApp.TryGet<ITimerService>(out ITimerService timer)) timer.Pause(timerHandle);
        }

        /// <summary>
        /// 恢复。
        /// </summary>
        public static void Resume(this TimerHandle timerHandle)
        {
            if (timerHandle.IsValid && GameApp.TryGet<ITimerService>(out ITimerService timer)) timer.Resume(timerHandle);
        }

        /// <summary>
        /// 等待计时器完成（按槽位完成信号驱动；服务未就绪返回已完成任务）。
        /// </summary>
        public static UniTask WaitAsync(this TimerHandle timerHandle, CancellationToken cancellationToken = default)
            => GameApp.TryGet<ITimerService>(out ITimerService timer)
                ? timer.WaitAsync(timerHandle, cancellationToken)
                : UniTask.CompletedTask;
    }
}