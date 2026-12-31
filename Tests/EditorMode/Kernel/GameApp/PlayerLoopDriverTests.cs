using System;
using System.Collections.Generic;
using System.Reflection;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using App = Moirai.Atropos.GameApp;

namespace Kernel.GameApp
{
    /// <summary>
    /// <see cref="PlayerLoopDriver"/> 的架构验收测试：帧时钟同帧采样、延迟缓冲按阶段隔离、订阅方抛异常不卡死注册、优先级插入、Gizmos / Pause 静态表转发与注销时机。
    /// </summary>
    /// <remarks>
    /// 经 <see cref="GameTime.Backend"/> 注入虚拟时钟，手动调用 <c>Drive*</c> 推进；不走 <see cref="PlayerLoopDriver.Initialize"/>， <br />
    /// 以免改写编辑器全局 PlayerLoop。异常隔离路径的 UTF 消噪经 <c>UtfLogExpect</c> 统一声明——声明位置即熔断告警的计时断言。
    /// </remarks>
    public class PlayerLoopDriverTests
    {
        #region 测试替身 [DOUBLES]

        private sealed class VirtualClock : GameTimeSource
        {
            public float Delta;
            public float UnscaledDelta;
            public float FixedDelta;

            public override double ScaledNow => 0d;
            public override double UnscaledNow => 0d;
            public override float DeltaTime => Delta;
            public override float UnscaledDeltaTime => UnscaledDelta;
            public override float FixedDeltaTime => FixedDelta;
        }

        /// <summary>
        /// 仅 Update 阶段——避开 Register 的三重载二义性。
        /// </summary>
        private class Probe : IUpdateHandler
        {
            private readonly List<string> _order;
            private readonly string _name;

            public int UpdateCalls;
            public float LastDelta;
            public Action DuringUpdate;
            public Exception ThrowOnUpdate;

            public Probe(string name, List<string> order = null)
            {
                _name = name;
                _order = order;
            }

            public void Update(float deltaTime, float unscaledDeltaTime)
            {
                UpdateCalls++;
                LastDelta = deltaTime;
                _order?.Add(_name);
                if (ThrowOnUpdate != null) throw ThrowOnUpdate;
                DuringUpdate?.Invoke();
            }
        }

        private sealed class PriorityProbe : Probe, IPlayerLoopPriority
        {
            public PriorityProbe(string name, List<string> order, int priority) : base(name, order)
            {
                Priority = priority;
            }

            public int Priority { get; }
        }

        /// <summary>
        /// 三阶段全实现，用于 RegisterAll 与"单阶段注册不得被升级"两项。
        /// </summary>
        private sealed class AllStagesProbe : IUpdateHandler, IFixedUpdateHandler, ILateUpdateHandler
        {
            public int UpdateCalls;
            public int FixedCalls;
            public int LateCalls;

            public void Update(float deltaTime, float unscaledDeltaTime) => UpdateCalls++;
            public void FixedUpdate(float fixedDeltaTime, float unscaledDeltaTime) => FixedCalls++;
            public void LateUpdate(float deltaTime, float unscaledDeltaTime) => LateCalls++;
        }

        private sealed class CallbackProbe
        {
            public int Calls;
            public Action Other;
            public bool RemoveOtherNextCall;
            public Exception ThrowOnRun;

            public void Run()
            {
                Calls++;
                if (ThrowOnRun != null) throw ThrowOnRun;
                if (!RemoveOtherNextCall) return;
                RemoveOtherNextCall = false;
                PlayerLoopDriver.RemoveUpdateCallback(Other);
            }
        }

        #endregion

        private VirtualClock _clock;
        private GameTimeSource _originalClock;
        private int _originalTripThreshold;

        [SetUp]
        public void SetUp()
        {
            _originalClock = GameTime.Backend;
            _clock = new VirtualClock();
            GameTime.Backend = _clock;
            // 熔断阈值是驱动器级静态配置，不随 ResetForTests 复位——用例改它必须自行还原
            _originalTripThreshold = PlayerLoopDriver.FailureTripThreshold;
            PlayerLoopDriver.ResetForTests(true);
        }

        [TearDown]
        public void TearDown()
        {
            PlayerLoopDriver.FailureTripThreshold = _originalTripThreshold;
            PlayerLoopDriver.ResetForTests(false);
            GameTime.Backend = _originalClock ?? new DefaultGameTimeSource();
        }

        #region 帧时钟 [FRAME CLOCK]

        [Test]
        public void DriveUpdate_SamplesFrameClockBeforeHandlers()
        {
            // 回归：采样曾排在回调循环之后，接口 Handler 读到的是上一帧的 delta
            _clock.Delta = 0.25f;
            _clock.UnscaledDelta = 0.5f;

            var probe = new Probe("h");
            PlayerLoopDriver.Register(probe);
            PlayerLoopDriver.DriveUpdate();

            Assert.AreEqual(1, probe.UpdateCalls);
            Assert.AreEqual(0.25f, probe.LastDelta, float.Epsilon);
        }

        [Test]
        public void DriveUpdate_WhenShutdown_DoesNothing()
        {
            PlayerLoopDriver.ResetForTests(false);
            var probe = new Probe("h");
            PlayerLoopDriver.Register(probe);

            PlayerLoopDriver.DriveUpdate();

            Assert.AreEqual(0, probe.UpdateCalls);
        }

        #endregion

        #region 延迟缓冲按阶段隔离 [PER-STAGE PENDING]

        [Test]
        public void AddLateCallbackDuringUpdate_LandsInLateStageOnly()
        {
            // 回归：共享的 pending 缓冲不带阶段信息，提交时会把 Late 回调兜底成 Update
            int seenLate = 0;
            var trigger = new Probe("trigger");
            trigger.DuringUpdate = () => PlayerLoopDriver.AddLateUpdateCallback(() => seenLate++);

            PlayerLoopDriver.Register(trigger);
            PlayerLoopDriver.DriveUpdate();

            Assert.AreEqual(0, seenLate, "Update 阶段不得触发 Late 回调");
            Assert.AreEqual(1, PlayerLoopDriver.LateUpdateCallbackCount);
            Assert.AreEqual(0, PlayerLoopDriver.UpdateCallbackCount);

            PlayerLoopDriver.DriveLateUpdate();
            Assert.AreEqual(1, seenLate);

            PlayerLoopDriver.DriveUpdate();
            Assert.AreEqual(0, PlayerLoopDriver.UpdateCallbackCount, "Late 回调不得回流到 Update");
            Assert.AreEqual(2, trigger.UpdateCalls);
        }


        [Test]
        public void RemoveDuringUpdate_AppliesAfterThisFramesIteration()
        {
            var first = new CallbackProbe();
            var second = new CallbackProbe();
            first.Other = second.Run;
            first.RemoveOtherNextCall = true;

            PlayerLoopDriver.AddUpdateCallback(first.Run);
            PlayerLoopDriver.AddUpdateCallback(second.Run);

            PlayerLoopDriver.DriveUpdate();
            Assert.AreEqual(1, second.Calls, "注销在本阶段迭代结束后提交，被注销者当帧仍被调用");
            Assert.AreEqual(1, PlayerLoopDriver.UpdateCallbackCount, "帧末已提交该注销");

            PlayerLoopDriver.DriveUpdate();
            Assert.AreEqual(2, first.Calls);
            Assert.AreEqual(1, second.Calls, "下一帧起不再调用");
            Assert.AreEqual(1, PlayerLoopDriver.UpdateCallbackCount);
        }





        #endregion

        #region 异常安全 [EXCEPTION SAFETY]


        [Test]
        public void UpdateHandler_ConsecutiveFailures_TripsAfterThreshold_StopsDriving()
        {
            // 回归：驱动器层没有隔离时，一个故障订户每帧截断整阶段且永不退出
            PlayerLoopDriver.FailureTripThreshold = 3;

            var bomb = new Probe("bomb") { ThrowOnUpdate = new InvalidOperationException("boom") };
            var healthy = new Probe("healthy");
            PlayerLoopDriver.Register(bomb);
            PlayerLoopDriver.Register(healthy);

            for (int frame = 1; frame <= 3; frame++)
            {
                // 开发构建按分级策略记录后上抛；第 3 次失败先熔断摘除再抛（Warning 声明位置即摘除帧的计时断言）
                UtfLogExpect.Error();
                if (frame == 3) UtfLogExpect.Warning();
                Assert.Throws<InvalidOperationException>(() => PlayerLoopDriver.DriveUpdate());
            }

            Assert.AreEqual(1, PlayerLoopDriver.UpdateHandlerCount, "只摘故障者，健康者必须留下");
            Assert.DoesNotThrow(() => PlayerLoopDriver.DriveUpdate());
            Assert.AreEqual(3, bomb.UpdateCalls, "熔断后不应有第 4 次尝试");
            Assert.AreEqual(1, healthy.UpdateCalls, "健康者应在故障者被摘除后的那一帧恢复驱动");
        }



        [Test]
        public void CoreUpdateCallback_RunsBeforeUserCallbacks()
        {
            // 回归：服务层心跳曾挤在用户回调表里，与该表的注册序绑定，可能被项目订户排到后面
            var order = new List<string>();
            PlayerLoopDriver.AddUpdateCallback(() => order.Add("user"));
            PlayerLoopDriver.SetCoreUpdateCallback(() => order.Add("core"));

            PlayerLoopDriver.DriveUpdate();

            Assert.AreEqual(new[] { "core", "user" }, order.ToArray());
        }




        #endregion

        #region 优先级与注册序 [PRIORITY]






        #endregion

        #region Unity 事件静态表 [UNITY EVENT TABLES]




        [Test]
        public void ClearHandlers_DropsEveryStageButKeepsDriverActive()
        {
            int coreCalls = 0;
            PlayerLoopDriver.Register(new Probe("h"));
            PlayerLoopDriver.AddUpdateCallback(() => { });
            PlayerLoopDriver.AddDrawGizmosCallback(() => { });
            PlayerLoopDriver.SetCoreUpdateCallback(() => coreCalls++);

            PlayerLoopDriver.ClearHandlers();

            Assert.AreEqual(0, PlayerLoopDriver.UpdateHandlerCount);
            Assert.AreEqual(0, PlayerLoopDriver.UpdateCallbackCount);
            Assert.IsFalse(PlayerLoopDriver.IsShutdown, "清注册表不应改变驱动活跃位");

            PlayerLoopDriver.DriveUpdate();
            Assert.AreEqual(0, coreCalls, "核心钩子属注册表的一部分，应一并清空（否则跨会话留残钩子）");
        }

        #endregion

        #region 线程契约 [THREAD AFFINITY]

        [Test]
        public void Register_FromBackgroundThread_FailsFast()
        {
            // 判据依赖 s_MainThreadId：SubsystemRegistration 钩子通常已捕获；万一为 0（顺序未定）
            // 就补上，避免用例被"未捕获即放行"的分支静默跳过。
            if (PlayerLoopDriver.s_MainThreadId == 0)
            {
                PlayerLoopDriver.s_MainThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
            }

            Exception caught = null;
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    PlayerLoopDriver.Register(new Probe("off-thread"));
                }
                catch (Exception exception)
                {
                    caught = exception;
                }
            });
            thread.IsBackground = true;
            thread.Start();
            thread.Join();

            Assert.IsNotNull(caught,
                "后台线程注册必须 fail-fast：注册表是裸数组 + 无锁计数，越线程写入只会静默丢订阅");
            Assert.AreEqual(0, PlayerLoopDriver.UpdateHandlerCount, "被拒绝的注册不应留下痕迹");
        }

        #endregion

        #region 公开门面 [PUBLIC FACADE]




        #endregion

    }
}
