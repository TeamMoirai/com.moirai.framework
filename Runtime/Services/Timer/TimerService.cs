using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Timer
{
    /// <summary>
    /// 计时器服务注册描述符：仅保留 settings 解析与容器预热所需的装配入口，用户面经 <see cref="GameApp.Timer"/> 访问。
    /// </summary>
    /// <remarks>
    /// 默认后端 <see cref="DefaultTimerBackend"/> 是时间轮（<c>Delay</c> 系列）与帧计时（<c>WaitFrame</c> 系列）两条泳道的复合外观， <br />
    /// 可在 <see cref="TimerServiceSettings"/> 中替换。 <br />
    /// </remarks>
    [ProviderHandlerHost(typeof(ITimerService), typeof(DefaultTimerBackend))]
    [UnityEngine.Scripting.Preserve]
    internal static partial class TimerService
    {
        #region 生命周期 [LIFECYCLE]

        /// <summary>
        /// 从 <see cref="TimerServiceSettings"/> 解析计时器处理器。
        /// </summary>
        /// <remarks>
        /// 由生成的懒装配链调用（预热在入图期、懒加载在世界就绪后）；解析出的实例经容器登记契约绑定。
        /// </remarks>
        /// <returns>settings 中配置的后端；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static ITimerService GetHandlerFromSettings()
        {
            return TimerServiceSettings.TimerServiceHandler;
        }

        #endregion

    }

    /// <summary>
    /// <c>ulong</c> 计时器句柄扩展。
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
        public static void Cancel(this ulong timerHandle)
        {
            if (timerHandle != 0UL && GameApp.TryGet<ITimerService>(out ITimerService timer)) timer.Cancel(timerHandle);
        }

        /// <summary>
        /// 句柄是否已结束（服务未就绪按已结束处理）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsDone(this ulong timerHandle) =>
            !GameApp.TryGet<ITimerService>(out ITimerService timer) || timer.IsDone(timerHandle);

        /// <summary>
        /// 剩余秒数（帧计时器返回 0；服务未就绪返回 0）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetLeftTime(this ulong timerHandle) =>
            GameApp.TryGet<ITimerService>(out ITimerService timer) ? timer.GetLeftTime(timerHandle) : 0f;

        /// <summary>
        /// 剩余帧数（时间计时器返回 0；服务未就绪返回 0）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int GetLeftFrames(this ulong timerHandle) =>
            GameApp.TryGet<ITimerService>(out ITimerService timer) ? timer.GetLeftFrames(timerHandle) : 0;

        /// <summary>
        /// 暂停。
        /// </summary>
        public static void Pause(this ulong timerHandle)
        {
            if (timerHandle != 0UL && GameApp.TryGet<ITimerService>(out ITimerService timer)) timer.Pause(timerHandle);
        }

        /// <summary>
        /// 恢复。
        /// </summary>
        public static void Resume(this ulong timerHandle)
        {
            if (timerHandle != 0UL && GameApp.TryGet<ITimerService>(out ITimerService timer)) timer.Resume(timerHandle);
        }

        /// <summary>
        /// 等待计时器完成（按槽位完成信号驱动；服务未就绪返回已完成任务）。
        /// </summary>
        public static UniTask WaitAsync(this ulong timerHandle, CancellationToken cancellationToken = default)
            => GameApp.TryGet<ITimerService>(out ITimerService timer)
                ? timer.WaitAsync(timerHandle, cancellationToken)
                : UniTask.CompletedTask;
    }
}
