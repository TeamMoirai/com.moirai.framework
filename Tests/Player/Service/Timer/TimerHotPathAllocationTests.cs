using System;
using Moirai.Atropos.Timer;
using NUnit.Framework;
using Testing;

namespace Service.Timer
{
    /// <summary>
    /// 定时器热路径 0-GC 验收：调度 + 取消、含挂起定时器的 Tick、注册与触发均不得产生托管分配。
    /// </summary>
    /// <remarks>
    /// 定时器是每帧驱动的核心服务，一次几十字节的抖动在真机上就是 GC 峰值与掉帧。 <br />
    /// 分配观测走 <c>GC.Alloc</c> 采样事件数（见 <see cref="AllocationCapture"/>）；采样探不到的运行时整组 Ignore，验收以 L3 玩家运行收到的采样为准。 <br />
    /// 经 <c>DefaultTimerBackend</c> 直驱（绕过外观的懒加载链路）；延迟取 3600s 保证测量窗内不触发。 <br />
    /// 回调为缓存的方法组字段——C# 9 不缓存方法组转换，裸写每次都会分配一个委托。
    /// </remarks>
    [TestFixture]
    [Category("Performance")]
    public sealed class TimerHotPathAllocationTests
    {
        // 缓存的委托：方法组到字段的转换只在静态初始化发生一次，测量窗内不分配
        private static readonly Action s_NoOp = OnNoOp;

        private static void OnNoOp()
        {
        }

        private DefaultTimerBackend _handler;

        [SetUp]
        public void SetUp()
        {
            _handler = new DefaultTimerBackend();
            ((Moirai.Atropos.IServiceLifecycle)_handler).Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            ((Moirai.Atropos.IServiceLifecycle)_handler)?.Destroy();
            _handler = null;
        }

        [Test]
        public void MeasureManaged_DetectsKnownAllocation()
        {
            AllocationCapture.CalibrateKnownAllocation();
        }

        [Test]
        public void ScheduleCancel_HotPath_AllocatesZeroBytes()
        {
            AllocationCapture.MeasureManaged("timer-schedule-cancel", 200, () =>
            {
                TimerHandle handle = _handler.Delay(3600f, s_NoOp);
                _handler.Cancel(handle);
            }, b => Assert.AreEqual(0, b, "调度+取消热路径不得产生任何托管分配"));
        }

        [Test]
        public void Tick_WithPendingTimers_AllocatesZeroBytes()
        {
            const int pending = 1000;
            for (int i = 0; i < pending; i++)
                _handler.Delay(3600f, s_NoOp);

            AllocationCapture.MeasureManaged("timer-tick-pending", 200,
                () => _handler.Tick(0f, 0.016f),
                b => Assert.AreEqual(0, b, $"含 {pending} 只挂起定时器的 Tick 不得分配"));
        }

        [Test]
        public void RegisterAndFire_AfterWarmup_AllocatesZeroBytes()
        {
            // 虚拟时钟让测量窗内每次注册都触发；用例不跨帧，换回前世界读不到这只时钟。
            // 起点取当前引擎时刻（轮游标由构造时时钟锚定，绝对值跳变会让游标永远追不上）；
            // 步长 52 tick（TICKS_PER_SECOND=1000）≤ 单 Tick 64 tick 的追赶预算——1.0s 步长=1000 tick，
            // 游标每轮落后 936 tick，测量窗内一火不发（0 触发缺陷的机制）。
            Moirai.Atropos.GameTimeSource original = Moirai.Atropos.GameTime.Backend;
            double now = Moirai.Atropos.GameTime.Backend.ScaledNow;
            Moirai.Atropos.GameTime.Backend = new VirtualClockHandler(() => now, () => now);
            int fired = 0;
            Action counted = () => fired++;
            const float fireDelay = 0.05f;
            const float fireStep = 0.052f;
            try
            {
                for (int i = 0; i < 64; i++) _handler.Delay(fireDelay, s_NoOp);
                now += fireStep;
                _handler.Tick(1f, 1f);
                _handler.CancelAll();

                // 派发计数自证（精确 1000），不借 MeasureManaged：它的契约含一次预热调用，计数会差一。
                int before = fired;
                for (int i = 0; i < 1_000; i++)
                {
                    _handler.Delay(fireDelay, counted);
                    now += fireStep;
                    _handler.Tick(1f, 1f);
                }

                Assert.AreEqual(1_000, fired - before, "测量窗内每只定时器都必须真实触发一次");

                AllocationCapture.MeasureManaged("timer-register-fire", 1_000, () =>
                {
                    _handler.Delay(fireDelay, counted);
                    now += fireStep;
                    _handler.Tick(1f, 1f);
                }, b => Assert.AreEqual(0, b, "注册与触发不得产生任何托管分配"));
            }
            finally
            {
                Moirai.Atropos.GameTime.Backend = original;
            }
        }
    }
}
