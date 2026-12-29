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
        [SetUp]
        public void SetUp() => GameServices.Shutdown();

        [TearDown]
        public void TearDown() => GameServices.Shutdown();

        [Test]
        public void Unbound_HandleOperations_DegradeToNoOpAndDefaults()
        {
            Assert.IsFalse(GameApp.IsAvailable<ITimerService>(), "前提：计时器服务未绑定");

            Assert.DoesNotThrow(() => 42UL.Cancel());
            Assert.DoesNotThrow(() => 42UL.Pause());
            Assert.DoesNotThrow(() => 42UL.Resume());

            Assert.IsTrue(42UL.IsDone(), "未就绪时句柄按已结束处理");
            Assert.AreEqual(0f, 42UL.GetLeftTime());
            Assert.AreEqual(0, 42UL.GetLeftFrames());
            Assert.IsTrue(42UL.WaitAsync().Status == UniTaskStatus.Succeeded, "未就绪时 WaitAsync 返回已完成任务");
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
            Assert.DoesNotThrow(() => 42UL.Cancel());
            Assert.DoesNotThrow(() => 42UL.Pause());
            Assert.DoesNotThrow(() => 42UL.Resume());
            Assert.IsTrue(42UL.IsDone());
            Assert.AreEqual(0f, 42UL.GetLeftTime());
            Assert.AreEqual(0, 42UL.GetLeftFrames());
            Assert.IsTrue(42UL.WaitAsync().Status == UniTaskStatus.Succeeded);
        }

        [Test]
        public void Bound_HandleOperations_ForwardToService()
        {
            var backend = new RecordingTimerHandler();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(ITimerService), backend);
            GameServices.Default.Initialize();
            try
            {
                Assert.IsFalse(42UL.IsDone());
                Assert.AreEqual(1.5f, 42UL.GetLeftTime());
                Assert.AreEqual(3, 42UL.GetLeftFrames());

                42UL.Pause();
                Assert.AreEqual(42UL, backend.LastPausedHandle);
                42UL.Resume();
                Assert.AreEqual(42UL, backend.LastResumedHandle);
                42UL.Cancel();
                Assert.AreEqual(42UL, backend.LastCancelledHandle);

                Assert.IsTrue(42UL.WaitAsync().Status == UniTaskStatus.Succeeded, "已绑定：转交服务实现");
                Assert.AreEqual(1, backend.WaitAsyncCalls);

                0UL.Cancel();
                0UL.Pause();
                0UL.Resume();
                Assert.AreEqual(0, backend.ZeroHandleCalls, "句柄 0 不转交服务");
            }
            finally
            {
                GameServices.Shutdown();
            }
        }

        private sealed class RecordingTimerHandler : ServiceBase, ITimerService
        {
            public ulong LastPausedHandle;
            public ulong LastResumedHandle;
            public ulong LastCancelledHandle;
            public int WaitAsyncCalls;
            public int ZeroHandleCalls;

            public ulong Delay(float delaySeconds, Action onComplete,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update) => 0UL;

            public ulong Delay<T>(float delaySeconds, Action<T> onComplete, T arg,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update) where T : class => 0UL;

            public ulong Delay(float delaySeconds, Action onComplete, Action<float> onUpdate,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update) => 0UL;

            public ulong DelayUnsafe(float delaySeconds, in TimerUnsafeBinding onComplete,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update) => 0UL;

            public ulong WaitFrame(int frames, Action onComplete,
                bool isLooped = false, TimerPhase phase = TimerPhase.Update) => 0UL;

            public ulong WaitFrame(int frames, Action<int> onUpdate,
                bool isLooped = false, TimerPhase phase = TimerPhase.Update) => 0UL;

            public ulong WaitFrameUnsafe(int frames, in TimerUnsafeBinding onComplete,
                bool isLooped = false, TimerPhase phase = TimerPhase.Update) => 0UL;

            public void Pause(ulong timerHandle)
            {
                if (timerHandle == 0UL) ZeroHandleCalls++;
                else LastPausedHandle = timerHandle;
            }

            public void PauseAll() { }
            public void Resume(ulong timerHandle)
            {
                if (timerHandle == 0UL) ZeroHandleCalls++;
                else LastResumedHandle = timerHandle;
            }
            public void ResumeAll() { }
            public void Restart(ulong timerHandle) { }
            public void Cancel(ulong timerHandle)
            {
                if (timerHandle == 0UL) ZeroHandleCalls++;
                else LastCancelledHandle = timerHandle;
            }
            public void CancelAll() { }

            public bool IsRunning(ulong timerHandle) => false;
            public float GetLeftTime(ulong timerHandle) => 1.5f;
            public int GetLeftFrames(ulong timerHandle) => 3;
            public bool IsDone(ulong timerHandle) => false;
            public float GetElapsed(ulong timerHandle) => 0f;
            public float GetDuration(ulong timerHandle) => 0f;
            public UniTask WaitAsync(ulong timerHandle, CancellationToken cancellationToken = default)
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
