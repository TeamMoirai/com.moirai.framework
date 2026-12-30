using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Timer;
using NUnit.Framework;

namespace Service.Timer
{
    /// <summary>
    /// <see cref="TimerHandleExtensions"/> 的未就绪/关停容错契约：句柄扩展是清理路径（<c>DelayTask.Reset</c>、池化对象 Dispose 取消句柄）
    /// 的必经入口，服务未绑定或世界关闭后必须降级为空操作/默认值，不得抛 <see cref="InvalidOperationException"/>。
    /// </summary>
    public sealed class TimerHandleExtensionsTests
    {
        private static readonly TimerHandle s_ValidHandle = new TimerHandle(42, 1, TimerLaneKinds.Wheel);

        [SetUp]
        public void SetUp() => GameServices.Shutdown();

        [TearDown]
        public void TearDown() => GameServices.Shutdown();

        [Test]
        public void Unbound_HandleOperations_DegradeToNoOpAndDefaults()
        {
            Assert.IsFalse(GameApp.IsAvailable<ITimerService>(), "前提：计时器服务未绑定");

            Assert.DoesNotThrow(() => s_ValidHandle.Cancel());
            Assert.DoesNotThrow(() => s_ValidHandle.Pause());
            Assert.DoesNotThrow(() => s_ValidHandle.Resume());

            Assert.IsTrue(s_ValidHandle.IsDone(), "未就绪时句柄按已结束处理");
            Assert.AreEqual(0f, s_ValidHandle.GetLeftTime());
            Assert.AreEqual(0, s_ValidHandle.GetLeftFrames());
            Assert.IsTrue(s_ValidHandle.WaitAsync().Status == UniTaskStatus.Succeeded, "未就绪时 WaitAsync 返回已完成任务");
        }

        [Test]
        public void AfterWorldShutdown_HandleOperations_DegradeToNoOpAndDefaults()
        {
            var backend = new RecordingTimerHandler();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(ITimerService), backend);
            GameServices.Default.Initialize();
            Assert.IsTrue(GameApp.IsAvailable<ITimerService>());

            GameServices.Shutdown();

            Assert.IsFalse(GameApp.IsAvailable<ITimerService>());
            Assert.DoesNotThrow(() => s_ValidHandle.Cancel());
            Assert.DoesNotThrow(() => s_ValidHandle.Pause());
            Assert.DoesNotThrow(() => s_ValidHandle.Resume());
            Assert.IsTrue(s_ValidHandle.IsDone());
            Assert.AreEqual(0f, s_ValidHandle.GetLeftTime());
            Assert.AreEqual(0, s_ValidHandle.GetLeftFrames());
            Assert.IsTrue(s_ValidHandle.WaitAsync().Status == UniTaskStatus.Succeeded);
        }

        [Test]
        public void Bound_HandleOperations_ForwardToService()
        {
            var backend = new RecordingTimerHandler();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(ITimerService), backend);
            GameServices.Default.Initialize();
            try
            {
                Assert.IsFalse(s_ValidHandle.IsDone());
                Assert.AreEqual(1.5f, s_ValidHandle.GetLeftTime());
                Assert.AreEqual(3, s_ValidHandle.GetLeftFrames());

                s_ValidHandle.Pause();
                Assert.AreEqual(s_ValidHandle, backend.LastPausedHandle);
                s_ValidHandle.Resume();
                Assert.AreEqual(s_ValidHandle, backend.LastResumedHandle);
                s_ValidHandle.Cancel();
                Assert.AreEqual(s_ValidHandle, backend.LastCancelledHandle);

                Assert.IsTrue(s_ValidHandle.WaitAsync().Status == UniTaskStatus.Succeeded, "已绑定：转交服务实现");
                Assert.AreEqual(1, backend.WaitAsyncCalls);

                TimerHandle.Invalid.Cancel();
                TimerHandle.Invalid.Pause();
                TimerHandle.Invalid.Resume();
                Assert.AreEqual(0, backend.ZeroHandleCalls, "句柄 0 不转交服务");
            }
            finally
            {
                GameServices.Shutdown();
            }
        }

        private sealed class RecordingTimerHandler : ServiceBase, ITimerService
        {
            public TimerHandle LastPausedHandle;
            public TimerHandle LastResumedHandle;
            public TimerHandle LastCancelledHandle;
            public int WaitAsyncCalls;
            public int ZeroHandleCalls;

            public TimerHandle Delay(float delaySeconds, Action onComplete,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update) => TimerHandle.Invalid;

            public TimerHandle Delay<T>(float delaySeconds, Action<T> onComplete, T arg,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update) where T : class => TimerHandle.Invalid;

            public TimerHandle Delay(float delaySeconds, Action onComplete, Action<float> onUpdate,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update) => TimerHandle.Invalid;

            public TimerHandle DelayUnsafe(float delaySeconds, in TimerUnsafeBinding onComplete,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update) => TimerHandle.Invalid;

            public TimerHandle WaitFrame(int frames, Action onComplete,
                bool isLooped = false, TimerPhase phase = TimerPhase.Update) => TimerHandle.Invalid;

            public TimerHandle WaitFrame(int frames, Action<int> onUpdate,
                bool isLooped = false, TimerPhase phase = TimerPhase.Update) => TimerHandle.Invalid;

            public TimerHandle WaitFrameUnsafe(int frames, in TimerUnsafeBinding onComplete,
                bool isLooped = false, TimerPhase phase = TimerPhase.Update) => TimerHandle.Invalid;

            public void Pause(TimerHandle timerHandle)
            {
                if (!timerHandle.IsValid) ZeroHandleCalls++;
                else LastPausedHandle = timerHandle;
            }

            public void PauseAll() { }
            public void Resume(TimerHandle timerHandle)
            {
                if (!timerHandle.IsValid) ZeroHandleCalls++;
                else LastResumedHandle = timerHandle;
            }
            public void ResumeAll() { }
            public void Restart(TimerHandle timerHandle) { }
            public void Cancel(TimerHandle timerHandle)
            {
                if (!timerHandle.IsValid) ZeroHandleCalls++;
                else LastCancelledHandle = timerHandle;
            }
            public void CancelAll() { }

            public bool IsRunning(TimerHandle timerHandle) => false;
            public float GetLeftTime(TimerHandle timerHandle) => 1.5f;
            public int GetLeftFrames(TimerHandle timerHandle) => 3;
            public bool IsDone(TimerHandle timerHandle) => false;
            public float GetElapsed(TimerHandle timerHandle) => 0f;
            public float GetDuration(TimerHandle timerHandle) => 0f;
            public UniTask WaitAsync(TimerHandle timerHandle, CancellationToken cancellationToken = default)
            {
                WaitAsyncCalls++;
                return UniTask.CompletedTask;
            }

            public void GetStatistics(out int activeCount, out int poolCapacity, out int peakActiveCount, out int freeCount)
            {
                activeCount = 0;
                poolCapacity = 0;
                peakActiveCount = 0;
                freeCount = 0;
            }

            public int GetAllTimers(TimerDebugInfo[] results) => 0;

#if UNITY_EDITOR
            public int GetStaleOneShotTimers(TimerDebugInfo[] results) => 0;
#endif
        }
    }
}
