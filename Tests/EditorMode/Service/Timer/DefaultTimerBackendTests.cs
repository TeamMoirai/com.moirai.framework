using System;
using Moirai.Atropos;
using Moirai.Atropos.Timer;
using Testing;
using NUnit.Framework;

namespace Service.Timer
{
    /// <summary>
    /// 四级时间轮（<see cref="DefaultTimerBackend"/>）行为测试。
    /// </summary>
    /// <remarks>经 <see cref="GameTime.Handler"/> 注入虚拟时钟处理器，以 50ms 步进推进；对外 API 为 <c>Delay</c> / <c>Pause</c> / <br />
    /// <c>Cancel</c>。 <br />
    /// </remarks>
    public class DefaultTimerBackendTests
    {
        private DefaultTimerBackend _handler;
        private GameTimeSource _originalGameTimeHandler;
        private double _now;
        private double _unscaledNow;
        private int _fired;

        [SetUp]
        public void SetUp()
        {
            _now = 100.0;
            _unscaledNow = 50.0;
            _fired = 0;
            // 记下夹具进入时的全局时钟后端，TearDown 原样归还（GameTime.Handler 是进程级 static）。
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

        private void Fire() => _fired++;

        private void Advance(double seconds)
        {
            int steps = (int)Math.Ceiling(seconds / 0.05);
            for (int i = 0; i < steps; i++)
            {
                _now += 0.05;
                _handler.Tick(0.05f, 0.05f);
            }
        }

        [Test]
        public void OnceTimer_FiresOnce_AfterDelayNotBefore()
        {
            var handle = _handler.Delay(2f, Fire);

            Assert.AreNotEqual(TimerHandle.Invalid, handle, "成功添加应返回非零句柄");
            Assert.IsTrue(_handler.IsRunning(handle));

            Advance(1.0);
            Assert.AreEqual(0, _fired, "延迟未到不应触发");

            Advance(1.5);
            Assert.AreEqual(1, _fired, "到期应恰好触发一次");

            Advance(2.0);
            Assert.AreEqual(1, _fired, "一次性计时器不应重复触发");
            Assert.IsFalse(_handler.IsRunning(handle));
        }

        [Test]
        public void LoopTimer_FiresRepeatedly()
        {
            var handle = _handler.Delay(1f, Fire, isLooped: true);

            Advance(0.5);
            Assert.AreEqual(0, _fired);

            Advance(3.0);
            Assert.AreEqual(3, _fired, "1 秒循环计时器 3.5 秒内应触发 3 次");
            Assert.IsTrue(_handler.IsRunning(handle), "循环计时器触发后应继续运行");
        }

        [Test]
        public void Pause_PausesTimer_Resume_ContinuesWithRemainingTime()
        {
            var handle = _handler.Delay(2f, Fire);

            Advance(1.0);
            _handler.Pause(handle);

            Assert.IsFalse(_handler.IsRunning(handle), "暂停后不应处于运行态");
            Assert.AreEqual(1f, _handler.GetLeftTime(handle), 0.05f, "暂停时应记录剩余时间");

            Advance(5.0);
            Assert.AreEqual(0, _fired, "暂停期间不应触发");

            _handler.Resume(handle);
            Assert.IsTrue(_handler.IsRunning(handle));

            Advance(0.5);
            Assert.AreEqual(0, _fired, "恢复后剩余时间未耗尽不应触发");

            Advance(0.75);
            Assert.AreEqual(1, _fired, "恢复后应按剩余时间触发");
        }

        [Test]
        public void Cancel_Cancels_AndIsIdempotent()
        {
            var handle = _handler.Delay(1f, Fire);

            _handler.Cancel(handle);
            _handler.Cancel(handle);

            Advance(2.0);

            Assert.AreEqual(0, _fired);
            Assert.IsFalse(_handler.IsRunning(handle));
            Assert.AreEqual(0f, _handler.GetLeftTime(handle), "失效句柄剩余时间应为 0");
        }

        #region 时钟污染 [CLOCK ANOMALY]

        /// <summary>
        /// 把虚拟时钟打成指定读数推一帧，再恢复到 <paramref name="restoreTo"/>。
        /// </summary>
        private void TickWithPollutedClock(double polluted, double restoreTo)
        {
            _now = polluted;
            _handler.Tick(0.05f, 0.05f);
            _now = restoreTo;
        }

        [Test]
        public void InfinityClockFrame_WheelKeepsOriginalSchedule()
        {
            // 回归：正无穷读数经饱和换算把游标推到 MAX_TICK，此后每帧最多追 64 tick 等于时间轮冻结，
            // 与修前 NaN 溢出到 long.MinValue 同构——异常帧必须整体不推进。
            var timer = _handler.Delay(2f, Fire);
            Advance(1.0);
            Assert.AreEqual(0, _fired);

            TickWithPollutedClock(double.PositiveInfinity, 101.0);

            Advance(1.5);
            Assert.AreEqual(1, _fired, "单帧正无穷时钟之后，计时器仍应按原触发时间到期");
            Assert.IsTrue(_handler.IsDone(timer));
        }

        #endregion

        #region 帧计时 [WAIT FRAME]

        /// <summary>
        /// 逐帧驱动 Update 阶段（不推进虚拟时钟——只推进帧计数）。
        /// </summary>
        private void TickFrames(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                _handler.Tick(0f, 0f);
            }
        }

        [Test]
        public void WaitFrame_FiresAfterExactFrames_ThenReleases()
        {
            int fired = 0;
            var handle = _handler.WaitFrame(3, () => fired++);

            TickFrames(2);
            Assert.AreEqual(0, fired, "帧数未到不应触发");
            Assert.IsTrue(_handler.IsRunning(handle));

            TickFrames(1);
            Assert.AreEqual(1, fired, "第 3 帧应恰好触发一次");
            Assert.IsTrue(_handler.IsDone(handle), "一次性帧计时完成后应结束");

            TickFrames(3);
            Assert.AreEqual(1, fired, "释放后不应重复触发");
        }

        [Test]
        public void WaitFrame_PauseThenResume_CompletesFromPausedPoint()
        {
            // 回归：Resume 曾对帧计时器误调用 AddToQueue 污染时间轮。
            int fired = 0;
            var handle = _handler.WaitFrame(3, () => fired++);

            TickFrames(1);
            _handler.Pause(handle);
            Assert.IsFalse(_handler.IsRunning(handle));

            TickFrames(5);
            Assert.AreEqual(0, fired, "暂停期间不应推进");

            _handler.Resume(handle);
            Assert.IsTrue(_handler.IsRunning(handle));

            TickFrames(2);
            Assert.AreEqual(1, fired, "恢复后应从未扣完的帧继续");
        }

        [Test]
        public void WaitFrame_ProgressCancelsSelf_ReusedSlotNotCompletedEarly()
        {
            // 回归：进度回调不标记 executing，回调内自取消会立即回收槽位，同帧新建的帧计时器正是复用该索引的接手者。
            int newFired = 0;
            TimerHandle newHandle = TimerHandle.Invalid;
            TimerHandle handle = TimerHandle.Invalid;
            handle = _handler.WaitFrame(2, (Action<int>)(frame =>
            {
                if (frame != 2)
                {
                    return;
                }

                _handler.Cancel(handle);
                newHandle = _handler.WaitFrame(3, () => newFired++);
            }));

            TickFrames(2);
            Assert.AreEqual(0, newFired, "前一个计时器的完成回调不得打到复用槽位的新计时器");
            Assert.IsTrue(_handler.IsRunning(newHandle));

            TickFrames(3);
            Assert.AreEqual(1, newFired, "新计时器应在自己的第 3 帧完成");
        }

        #endregion
    }
}
