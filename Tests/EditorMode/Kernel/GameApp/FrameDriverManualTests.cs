using System.Collections.Generic;
using Moirai.Atropos;
using NUnit.Framework;
using UnityEngine;
using App = Moirai.Atropos.GameApp;

namespace Kernel.GameApp
{
    /// <summary>
    /// 手动驱动的契约：环境泵空转、可控时钟换入换出、单步按 Fixed → Update → Late 推进且三阶段读同一份时间。
    /// </summary>
    /// <remarks>
    /// 经 <see cref="PlayerLoopDriver.ResetForTests"/> 复位注册表后直接打 <c>Drive*</c> 入口与 <see cref="App.StepFrame"/>，不触碰 PlayerLoop 注入。 <br />
    /// <see cref="App.DriveMode"/> 必须随用例归位，否则手动驱动会串到同域内后跑的驱动器套件。
    /// </remarks>
    public class FrameDriverManualTests
    {
        private const double EPSILON = 1e-6;

        /// <summary>读数可写的虚拟时钟，用来断言换出手动时钟后原时间源原样归还。</summary>
        private sealed class MutableClock : GameTimeSource
        {
            public double Now;

            public override double ScaledNow => Now;
            public override double UnscaledNow => Now;
        }

        /// <summary>记录到达顺序与各阶段读到的帧时间。</summary>
        private sealed class StageProbe : IUpdateHandler, IFixedUpdateHandler, ILateUpdateHandler
        {
            public readonly List<string> Order = new List<string>();

            public float FixedScaledDelta = -1f;
            public float UpdateScaledDelta = -1f;
            public float LateScaledDelta = -1f;
            public float UnscaledDelta = -1f;
            public int UpdateFrame = -1;
            public int FixedFrame = -1;
            public int LateFrame = -1;

            public void Update(float deltaTime, float unscaledDeltaTime)
            {
                Order.Add("Update");
                UpdateScaledDelta = deltaTime;
                UnscaledDelta = unscaledDeltaTime;
                UpdateFrame = GameTime.frameCount;
            }

            public void FixedUpdate(float fixedDeltaTime, float unscaledDeltaTime)
            {
                Order.Add("Fixed");
                FixedScaledDelta = fixedDeltaTime;
                UnscaledDelta = unscaledDeltaTime;
                FixedFrame = GameTime.frameCount;
            }

            public void LateUpdate(float deltaTime, float unscaledDeltaTime)
            {
                Order.Add("Late");
                LateScaledDelta = deltaTime;
                LateFrame = GameTime.frameCount;
            }
        }

        private GameTimeSource _originalClock;
        private float _originalTimeScale;

        [SetUp]
        public void SetUp()
        {
            _originalClock = GameTime.Handler;
            _originalTimeScale = Time.timeScale;
            PlayerLoopDriver.ResetForTests(true);
        }

        [TearDown]
        public void TearDown()
        {
            PlayerLoopDriver.ResetForTests(false);
            GameTime.Handler = _originalClock;
            Time.timeScale = _originalTimeScale;
        }

        [Test]
        public void SwitchToManual_InstallsControllableClock_AlignedToPrevious()
        {
            var previous = new MutableClock { Now = 12.5d };
            GameTime.Handler = previous;

            App.DriveMode = EDriveMode.Manual;

            Assert.AreEqual(EDriveMode.Manual, App.DriveMode);
            Assert.IsTrue(PlayerLoopDriver.HasControllableClock);
            Assert.AreNotSame(previous, GameTime.Handler);
            Assert.AreEqual(12.5d, GameTime.Handler.UnscaledNow, EPSILON);
        }

        [Test]
        public void SwitchBackToAuto_RestoresRevivedPreviousClock()
        {
            var previous = new MutableClock { Now = 3d };
            GameTime.Handler = previous;
            App.DriveMode = EDriveMode.Manual;

            App.DriveMode = EDriveMode.Auto;

            Assert.AreEqual(EDriveMode.Auto, App.DriveMode);
            Assert.IsFalse(PlayerLoopDriver.HasControllableClock);
            Assert.AreSame(previous, GameTime.Handler);
            Assert.AreEqual(EServiceState.Initialized, previous.State);
        }

        [Test]
        public void StepFrame_DrivesFixedUpdateLateInOrder_OnSharedClockSnapshot()
        {
            App.DriveMode = EDriveMode.Manual;
            var probe = new StageProbe();
            App.AddFrameHandler(probe);
            int frameBefore = GameTime.Handler.FrameCount;

            App.StepFrame(0.02f);

            Assert.AreEqual(new[] { "Fixed", "Update", "Late" }, probe.Order);
            Assert.AreEqual(0.02f, probe.UnscaledDelta);
            Assert.AreEqual(0.02f, probe.UpdateScaledDelta);
            Assert.AreEqual(0.02f, probe.LateScaledDelta);
            Assert.AreEqual(Time.fixedDeltaTime, probe.FixedScaledDelta);
            Assert.AreEqual(frameBefore + 1, probe.UpdateFrame);
            Assert.AreEqual(frameBefore + 1, probe.FixedFrame);
            Assert.AreEqual(frameBefore + 1, probe.LateFrame);
        }

        [Test]
        public void StepFrame_AdvancesClock_ByStepDelta_ScaledByTimeScale()
        {
            Time.timeScale = 0.5f;
            var previous = new MutableClock { Now = 10d };
            GameTime.Handler = previous;
            App.DriveMode = EDriveMode.Manual;
            int frameBefore = GameTime.Handler.FrameCount;

            App.StepFrame(0.1f);
            App.StepFrame(0.1f);

            Assert.AreEqual(10.2d, GameTime.Handler.UnscaledNow, EPSILON);
            Assert.AreEqual(10.1d, GameTime.Handler.ScaledNow, EPSILON);
            Assert.AreEqual(0.1f, GameTime.unscaledDeltaTime);
            Assert.AreEqual(0.05f, GameTime.deltaTime);
            Assert.AreEqual(frameBefore + 2, GameTime.frameCount);
        }

        [Test]
        public void StepFrame_WithTimeScaleZero_FreezesScaledTime_ButAdvancesUnscaled()
        {
            Time.timeScale = 0f;
            App.DriveMode = EDriveMode.Manual;
            double scaledBefore = GameTime.Handler.ScaledNow;
            double unscaledBefore = GameTime.Handler.UnscaledNow;

            App.StepFrame(0.1f);

            Assert.AreEqual(scaledBefore, GameTime.Handler.ScaledNow, EPSILON);
            Assert.AreEqual(unscaledBefore + 0.1d, GameTime.Handler.UnscaledNow, EPSILON);
            Assert.AreEqual(0f, GameTime.deltaTime);
        }

        [Test]
        public void ManualDrive_EnvironmentEntriesAreSuspended()
        {
            int updates = 0;
            App.AddUpdateListener(() => updates++);
            App.DriveMode = EDriveMode.Manual;
            // 编辑态下引擎时钟随测试运行器泵帧（frameCount 非零），只断相对增量
            int frameBefore = GameTime.Handler.FrameCount;

            PlayerLoopDriver.DriveUpdate();
            PlayerLoopDriver.DriveFixedUpdate();
            PlayerLoopDriver.DriveLateUpdate();

            Assert.AreEqual(0, updates);
            Assert.AreEqual(frameBefore, GameTime.Handler.FrameCount);

            App.DriveMode = EDriveMode.Auto;
            PlayerLoopDriver.DriveUpdate();
            Assert.AreEqual(1, updates);
        }

        [Test]
        public void StepFrame_InAutoMode_Throws()
        {
            GameException exception = Assert.Throws<GameException>(() => App.StepFrame(1f));

            StringAssert.Contains("手动驱动", exception.Message);
        }

        [Test]
        public void SwitchToManual_WhileDriverOffline_KeepsEngineClock_AndStepIsNoOp()
        {
            PlayerLoopDriver.ResetForTests(false);
            var probe = new StageProbe();
            App.AddFrameHandler(probe);

            App.DriveMode = EDriveMode.Manual;

            Assert.IsFalse(PlayerLoopDriver.HasControllableClock);
            App.StepFrame(1f);
            Assert.IsEmpty(probe.Order);
        }

        [Test]
        public void SeekControllableClock_RepositionsManualClock_ForResimulation()
        {
            var previous = new MutableClock { Now = 2d };
            GameTime.Handler = previous;
            Time.timeScale = 0.5f;
            App.DriveMode = EDriveMode.Manual;

            PlayerLoopDriver.SeekControllableClock(6d);

            Assert.AreEqual(6d, GameTime.Handler.UnscaledNow, EPSILON);
            Assert.AreEqual(4d, GameTime.Handler.ScaledNow, EPSILON);

            App.StepFrame(0.5f);
            Assert.AreEqual(6.5d, GameTime.Handler.UnscaledNow, EPSILON);
        }

        [Test]
        public void InitializeInEditMode_PumpsByEditorUpdate_InsteadOfPlayerLoop()
        {
            Assert.IsFalse(PlayerLoopInjector.IsInjected, "前提：编辑器循环里不该挂着框架标记");
            var previous = new MutableClock { Now = 1d };
            GameTime.Handler = previous;

            PlayerLoopDriver.Initialize();
            try
            {
                Assert.IsTrue(PlayerLoopDriver.IsEditorDriven);
                Assert.IsTrue(PlayerLoopDriver.IsEditorPumpRunning);
                Assert.IsFalse(PlayerLoopInjector.IsInjected);
                Assert.IsTrue(PlayerLoopDriver.HasControllableClock);
                Assert.AreEqual(1d, GameTime.Handler.UnscaledNow, EPSILON);
            }
            finally
            {
                PlayerLoopDriver.Shutdown();
            }

            Assert.IsTrue(PlayerLoopDriver.IsShutdown);
            Assert.IsFalse(PlayerLoopDriver.IsEditorPumpRunning);
            Assert.IsFalse(PlayerLoopDriver.IsEditorDriven);
            Assert.AreSame(previous, GameTime.Handler);
        }

        [Test]
        public void EditorTick_StepsOneFrame_AndIsSuspendedInManualDrive()
        {
            var previous = new MutableClock { Now = 1d };
            GameTime.Handler = previous;
            PlayerLoopDriver.Initialize();
            try
            {
                var probe = new StageProbe();
                App.AddFrameHandler(probe);

                App.DriveMode = EDriveMode.Manual;
                PlayerLoopDriver.EditorTick();
                Assert.IsEmpty(probe.Order);

                App.DriveMode = EDriveMode.Auto;
                PlayerLoopDriver.EditorTick();

                Assert.AreEqual(new[] { "Fixed", "Update", "Late" }, probe.Order);
                Assert.AreEqual(1, GameTime.Handler.FrameCount);
                Assert.LessOrEqual(GameTime.unscaledDeltaTime, Time.maximumDeltaTime);
            }
            finally
            {
                PlayerLoopDriver.Shutdown();
            }
        }

        [Test]
        public void SeekControllableClock_WithoutManualClock_IsNoOp()
        {
            var previous = new MutableClock { Now = 2d };
            GameTime.Handler = previous;

            PlayerLoopDriver.SeekControllableClock(6d);

            Assert.AreSame(previous, GameTime.Handler);
        }
    }
}
