using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Timer;
using Testing;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Service.Timer
{
    /// <summary>
    /// 复合路由 + 双引擎架构测试：跨泳道隔离、句柄复用 ABA、Fixed/Late 延后派发、Unsafe 绑定、进度回调、All 系列、GetLeftFrames、复合真实并发峰值、WaitAsync 完成/取消/已结束。
    /// </summary>
    /// <remarks>经 <see cref="GameTime.Handler"/> 注入虚拟时钟，手动驱动 <c>Tick/FixedTick/LateTick</c>。</remarks>
    public class DefaultTimerBackendArchitectureTests
    {
        private DefaultTimerBackend _handler;
        private GameTimeSource _originalGameTimeHandler;
        private double _now;
        private double _unscaledNow;

        [SetUp]
        public void SetUp()
        {
            _now = 1000.0;
            _unscaledNow = 1000.0;
            // 记下夹具进入时的全局时钟后端，TearDown 原样归还——覆盖成 DefaultGameTimeSource
            // 会把别的用例依赖的实现改掉（GameTime.Handler 是进程级 static）。
            _originalGameTimeHandler = GameTime.Handler;
            GameTime.Handler = new VirtualClockHandler(() => _now, () => _unscaledNow);
            _handler = new DefaultTimerBackend();
            ((Moirai.Atropos.IServiceLifecycle)_handler).Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            // 还原全局时钟必须放 finally：Shutdown 抛异常时不归还，会把虚拟时钟泄漏给后续所有用例
            try
            {
                ((Moirai.Atropos.IServiceLifecycle)_handler).Destroy();
            }
            finally
            {
                _handler = null;
                GameTime.Handler = _originalGameTimeHandler;
            }
        }

        /// <summary>
        /// 推进缩放与非缩放时钟（默认二者同步）并按 50ms 步进驱动 Update Tick。
        /// </summary>
        private void Advance(double seconds, bool advanceUnscaled = true)
        {
            int steps = (int)Math.Ceiling(seconds / 0.05);
            for (int i = 0; i < steps; i++)
            {
                _now += 0.05;
                if (advanceUnscaled)
                {
                    _unscaledNow += 0.05;
                }

                _handler.Tick(0.05f, 0.05f);
            }
        }

        /// <summary>
        /// 仅推进帧计数（冻结时钟），驱动 Update Tick 一帧。
        /// </summary>
        private void FrameTick(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _handler.Tick(0f, 0f);
            }
        }

        #region 跨泳道隔离 & ABA

        [Test]
        public void WheelAndFrameHandles_AreIndependent()
        {
            int wheelFired = 0;
            int frameFired = 0;
            TimerHandle wheel = _handler.Delay(5f, () => wheelFired++);
            TimerHandle frame = _handler.WaitFrame(3, () => frameFired++);

            // 取消 wheel 不应影响 frame（路由按泳道号，二者互不串台）。
            _handler.Cancel(wheel);
            FrameTick(3);

            Assert.AreEqual(1, frameFired, "frame 计时器应照常在第 3 帧触发");
            Assert.AreEqual(0, wheelFired, "被取消的 wheel 计时器不应触发");
            Assert.IsTrue(_handler.IsDone(wheel));
            Assert.IsTrue(_handler.IsDone(frame));
        }

        #endregion

        #region Fixed/Late 延后派发

        [Test]
        public void Delay_FixedPhase_DeferredUntilFixedTick()
        {
            int fired = 0;
            _handler.Delay(0.5f, () => fired++, phase: TimerPhase.FixedUpdate);

            Advance(1.0);
            Assert.AreEqual(0, fired, "Update Tick 只登记延后，不应在 Update 阶段触发 Fixed 计时器");

            _handler.FixedTick(0f, 0f);
            Assert.AreEqual(1, fired, "FixedTick 才派发 Fixed 阶段计时器");
        }

        #endregion

        #region Unsafe 绑定（Action 委托路径，无需 unsafe 上下文）

        #endregion

        #region 进度回调

        #endregion

        #region All 系列

        #endregion

        #region GetLeftFrames

        #endregion

        #region 复合真实并发峰值（#4）

        [Test]
        public void CompositePeak_IsTrueConcurrency_NotSumOfEnginePeaks()
        {
            // 先建立 wheel 峰值 3，随后全部取消；再在 frame 建 2。
            // 相加式两引擎峰值会误报 3+2=5，真实并发峰值应为 3。
            var wheelHandles = new List<TimerHandle>();
            for (int i = 0; i < 3; i++)
            {
                wheelHandles.Add(_handler.Delay(100f, () => { }));
            }

            _handler.GetStatistics(out _, out _, out int peakAfterWheel, out _);
            Assert.AreEqual(3, peakAfterWheel);

            foreach (TimerHandle h in wheelHandles)
            {
                _handler.Cancel(h);
            }

            _handler.WaitFrame(100, () => { });
            _handler.WaitFrame(100, () => { });

            _handler.GetStatistics(out int active, out _, out int peak, out _);
            Assert.AreEqual(2, active);
            Assert.AreEqual(3, peak, "复合峰值应记录真实并发最大值，而非两引擎峰值之和");
        }

        #endregion

        #region WaitAsync

        [UnityTest]
        public IEnumerator WaitAsync_OnCompletion_Resolves() => WaitForTask(async () =>
        {
            int fired = 0;
            TimerHandle handle = _handler.Delay(1f, () => fired++);
            // 直接打 _handler 实例：handle.WaitAsync() 扩展走的是静态 GameApp.Timer.s_Handler，
            // 单测里通常为 null → 退化成 CompletedTask，根本测不到信号路径。
            UniTask awaiter = _handler.WaitAsync(handle);

            Advance(1.5);

            await awaiter;
            Assert.AreEqual(1, fired, "完成信号应在计时器释放的同帧唤醒 await 方");
            Assert.IsTrue(_handler.IsDone(handle));
        });

        [UnityTest]
        public IEnumerator WaitAsync_Cancellation_Throws() => WaitForTask(async () =>
        {
            TimerHandle handle = _handler.Delay(100f, () => { });
            using var cts = new CancellationTokenSource();
            UniTask awaiter = _handler.WaitAsync(handle, cts.Token);

            cts.Cancel();

            // 不依赖 NUnit ThrowsAsync 的跨版本返回差异，直接 await 并捕获。
            bool canceled = false;
            try
            {
                await awaiter;
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }

            Assert.IsTrue(canceled, "取消 CancellationToken 应使 WaitAsync 抛 OperationCanceledException");
        });

        /// <summary>
        /// EditMode 无 SynchronizationContext：UniTask/Task 续体落线程池必败（NUnit 报 non-void return value 或主线程违例）。
        /// 统一经 <c>[UnityTest]</c> 协程泵 <c>UniTask.ToCoroutine</c> 执行 async 主体；断言异常原样上抛。
        /// </summary>
        private static IEnumerator WaitForTask(Func<UniTask> body) => UniTask.ToCoroutine(async () => await body());

        #endregion

        #region 关停安全 & 泳道独立预热

        [Test]
        public void Shutdown_ThenHandleAndScheduleOperations_DegradeSafely()
        {
            TimerHandle wheelHandle = _handler.Delay(100f, () => { });
            TimerHandle frameHandle = _handler.WaitFrame(100, () => { });
            Assert.IsFalse(_handler.IsDone(wheelHandle));
            Assert.IsFalse(_handler.IsDone(frameHandle));

            ((Moirai.Atropos.IServiceLifecycle)_handler).Destroy();

            // 关停后不得抛：句柄一律按"已结束"降级，新注册返回 0 句柄，阶段驱动与 All 系列为空操作。
            Assert.IsTrue(_handler.IsDone(wheelHandle));
            Assert.IsTrue(_handler.IsDone(frameHandle));
            Assert.IsFalse(_handler.IsRunning(wheelHandle));
            Assert.AreEqual(0, _handler.GetLeftFrames(frameHandle));
            Assert.AreEqual(0f, _handler.GetLeftTime(wheelHandle));
            Assert.AreEqual(TimerHandle.Invalid, _handler.Delay(1f, () => { }));
            Assert.AreEqual(TimerHandle.Invalid, _handler.WaitFrame(1, () => { }));

            Assert.DoesNotThrow(() =>
            {
                _handler.Pause(wheelHandle);
                _handler.Resume(frameHandle);
                _handler.Restart(wheelHandle);
                _handler.Cancel(frameHandle);
                _handler.PauseAll();
                _handler.ResumeAll();
                _handler.CancelAll();
                _handler.Tick(0.05f, 0.05f);
                _handler.FixedTick(0.05f, 0.05f);
                _handler.LateTick(0.05f, 0.05f);
                _handler.WaitAsync(wheelHandle).GetAwaiter().GetResult();
            });

            _handler.GetStatistics(out int activeCount, out int poolCapacity, out _, out int freeCount);
            Assert.AreEqual(0, activeCount);
            Assert.AreEqual(0, poolCapacity, "关停后池容量计数须归零，否则过期句柄会穿过范围判定撞进已置空的页数组");
            Assert.AreEqual(0, freeCount);
        }

        #endregion

        #region 延后列表与进度列表归属

        [Test]
        public void FixedAndLateLoopTimers_Retrigger_AcrossFrames()
        {
            // 延后触发列表的归属位必须随排空清除，否则循环型 Fixed/Late 计时器只会触发一次。
            int fixedFired = 0;
            int lateFired = 0;
            TimerHandle fixedHandle = _handler.Delay(0.05f, () => fixedFired++, isLooped: true, phase: TimerPhase.FixedUpdate);
            TimerHandle lateHandle = _handler.Delay(0.05f, () => lateFired++, isLooped: true, phase: TimerPhase.LateUpdate);

            for (int round = 0; round < 3; round++)
            {
                Advance(0.05);
                _handler.FixedTick(0.05f, 0.05f);
                _handler.LateTick(0.05f, 0.05f);
            }

            Assert.GreaterOrEqual(fixedFired, 2, "Fixed 循环计时器应跨帧重复延后触发");
            Assert.GreaterOrEqual(lateFired, 2, "Late 循环计时器应跨帧重复延后触发");

            _handler.Cancel(fixedHandle);
            _handler.Cancel(lateHandle);
        }

        #endregion
    }
}
