using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Timer;
using NUnit.Framework;

namespace Service.Kernel
{
    /// <summary>
    /// 用户面服务入口 <see cref="GameApp"/> 的访问契约：未绑定抛 <see cref="InvalidOperationException"/>，
    /// 已绑定直调接口，容器关停后自动失效；<see cref="GameApp.TryGet{T}"/> 提供不抛的探测路径。
    /// </summary>
    public sealed class FacadeWritePathTests
    {
        private static readonly TimerHandle s_Handle123 = new TimerHandle(123, 1, TimerLaneKinds.Wheel);
        private static readonly TimerHandle s_Handle77 = new TimerHandle(77, 1, TimerLaneKinds.Wheel);

        [SetUp]
        public void SetUp()
        {
            GameServices.Shutdown();
            TimerService.Internal_UseHandler(null);
        }

        [TearDown]
        public void TearDown()
        {
            TimerService.Internal_UseHandler(null);
            GameServices.Shutdown();
        }

        [Test]
        public void GameApp_ExposesContractInterfacesOnly()
        {
            string[] properties =
            {
                "Timer", "Audio", "Asset", "UI", "Scene", "ObjectPool",
                "Procedure", "Localization", "Input", "Save", "ConfigTable", "Debugger",
            };
            foreach (string name in properties)
            {
                System.Reflection.PropertyInfo property = typeof(GameApp).GetProperty(name);
                Assert.IsNotNull(property, "GameApp 缺少服务入口属性：" + name);
                Assert.IsTrue(property.PropertyType.IsInterface, "GameApp." + name + " 应直接暴露契约接口，实际：" + property.PropertyType.FullName);
                Assert.IsEmpty(property.GetIndexParameters(), "GameApp." + name + " 不应为索引器");
            }
        }

        [Test]
        public void GameApp_WhenServiceUnavailable_ThrowsInvalidOperationException()
        {
            Assert.IsFalse(GameApp.IsAvailable<ITimerService>());
            Assert.IsFalse(GameApp.TryGet<ITimerService>(out ITimerService service));
            Assert.IsNull(service);
            Assert.Throws<InvalidOperationException>(() => { _ = GameApp.Timer; });
            Assert.Throws<InvalidOperationException>(() => GameApp.Get<ITimerService>());
        }

        [Test]
        public void GameApp_WhenServiceBound_DelegatesToInterface()
        {
            var backend = new RecordingTimerHandler();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(ITimerService), backend);
            GameServices.Default.Initialize();
            try
            {
                Assert.IsTrue(GameApp.IsAvailable<ITimerService>());
                Assert.AreSame(backend, GameApp.Timer);
                Assert.AreEqual(s_Handle123, GameApp.Timer.Delay(1f, static () => { }), "已绑定处理器应直接转发");
                Assert.AreEqual(1, backend.DelayCalls);

                GameApp.Timer.Pause(s_Handle77);
                Assert.AreEqual(s_Handle77, backend.LastPausedHandle);

                GameApp.Timer.CancelAll();
                Assert.AreEqual(1, backend.CancelAllCalls);
            }
            finally
            {
                GameServices.Shutdown();
            }
        }

        [Test]
        public void GameApp_AfterWorldShutdown_InvalidatesAndThrows()
        {
            var backend = new RecordingTimerHandler();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(ITimerService), backend);
            GameServices.Default.Initialize();
            Assert.IsTrue(GameApp.IsAvailable<ITimerService>());

            GameServices.Shutdown();

            Assert.IsFalse(GameApp.IsAvailable<ITimerService>());
            Assert.Throws<InvalidOperationException>(() => { _ = GameApp.Timer; });
        }

        private sealed class RecordingTimerHandler : ServiceBase, ITimerService
        {
            public int DelayCalls;
            public int CancelAllCalls;
            public TimerHandle LastPausedHandle;

            public TimerHandle Delay(float delaySeconds, Action onComplete,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update)
            {
                DelayCalls++;
                return s_Handle123;
            }

            public TimerHandle Delay<T>(float delaySeconds, Action<T> onComplete, T arg,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update) where T : class
                => s_Handle123;

            public TimerHandle Delay(float delaySeconds, Action onComplete, Action<float> onUpdate,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update)
                => s_Handle123;

            public TimerHandle DelayUnsafe(float delaySeconds, in TimerUnsafeBinding onComplete,
                bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update)
                => s_Handle123;

            public TimerHandle WaitFrame(int frames, Action onComplete,
                bool isLooped = false, TimerPhase phase = TimerPhase.Update) => TimerHandle.Invalid;

            public TimerHandle WaitFrame(int frames, Action<int> onUpdate,
                bool isLooped = false, TimerPhase phase = TimerPhase.Update) => TimerHandle.Invalid;

            public TimerHandle WaitFrameUnsafe(int frames, in TimerUnsafeBinding onComplete,
                bool isLooped = false, TimerPhase phase = TimerPhase.Update) => TimerHandle.Invalid;

            public void Pause(TimerHandle timerHandle) => LastPausedHandle = timerHandle;
            public void PauseAll() { }
            public void Resume(TimerHandle timerHandle) { }
            public void ResumeAll() { }
            public void Restart(TimerHandle timerHandle) { }
            public void Cancel(TimerHandle timerHandle) { }
            public void CancelAll() => CancelAllCalls++;

            public bool IsRunning(TimerHandle timerHandle) => false;
            public float GetLeftTime(TimerHandle timerHandle) => 0f;
            public int GetLeftFrames(TimerHandle timerHandle) => 0;
            public bool IsDone(TimerHandle timerHandle) => true;
            public float GetElapsed(TimerHandle timerHandle) => 0f;
            public float GetDuration(TimerHandle timerHandle) => 0f;
            public UniTask WaitAsync(TimerHandle timerHandle, CancellationToken cancellationToken = default) => UniTask.CompletedTask;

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
