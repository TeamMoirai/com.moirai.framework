using System;
using Moirai.Atropos;
using NUnit.Framework;
using App = Moirai.Atropos.GameApp;

namespace Kernel.GameApp
{
    /// <summary>
    /// <see cref="ReplayTimeline"/> 的契约：录制落快照与输入，寻址与倒放经确定性重演复现每一步的状态。
    /// </summary>
    /// <remarks>
    /// 参与者是位置 + 速度的最小确定性模型：速度作输入、位置作状态，帧订户按「位置 += 速度 × 步长」积分。 <br />
    /// 夹具自管驱动器复位与手动模式归位；录制前提（驱动器在线）由 <see cref="PlayerLoopDriver.ResetForTests"/> 供出。
    /// </remarks>
    public class ReplayTimelineTests
    {
        /// <summary>最小确定性参与者：速度作输入，位置按帧积分；同时是帧订户。</summary>
        private sealed class Mover : IReplayParticipant, IUpdateHandler
        {
            public float Position;
            public float Velocity;
            public int RestoreCalls;
            public int ApplyCalls;

            public void Update(float deltaTime, float unscaledDeltaTime) => Position += Velocity * deltaTime;

            public object CaptureState() => Position;
            public void RestoreState(object state)
            {
                RestoreCalls++;
                Position = (float)state;
            }

            public object CaptureInput() => Velocity;
            public void ApplyInput(object input, int step)
            {
                ApplyCalls++;
                Velocity = (float)input;
            }
        }

        private const float STEP = 0.1f;

        private GameTimeSource _originalClock;
        private ReplayTimeline _timeline;
        private Mover _mover;

        [SetUp]
        public void SetUp()
        {
            _originalClock = GameTime.Handler;
            PlayerLoopDriver.ResetForTests(true);
            _mover = new Mover();
            _timeline = new ReplayTimeline(STEP, snapshotInterval: 3);
            _timeline.Register(_mover);
            App.AddUpdateHandler(_mover);
        }

        [TearDown]
        public void TearDown()
        {
            _timeline.Dispose();
            App.RemoveUpdateHandler(_mover);
            PlayerLoopDriver.ResetForTests(false);
            GameTime.Handler = _originalClock;
        }

        /// <summary>录制 10 步：速度按步取 [1,2,3,4] 循环，返回每步结束时的位置。</summary>
        private float[] RecordTenSteps()
        {
            var positions = new float[10];
            _timeline.BeginRecord();

            for (int i = 0; i < 10; i++)
            {
                _mover.Velocity = (i % 4) + 1;
                _timeline.RecordStep();
                positions[i] = _mover.Position;
            }

            _timeline.EndRecord();
            return positions;
        }

        [Test]
        public void Record_StepsAdvanceAndSnapshotKeyframes()
        {
            float[] positions = RecordTenSteps();

            Assert.AreEqual(EReplayState.Paused, _timeline.State);
            Assert.AreEqual(10, _timeline.Length);
            Assert.AreEqual(10, _timeline.CurrentStep);
            Assert.AreEqual(EDriveMode.Manual, App.DriveMode, "录制期间驱动保持手动");
            Assert.AreEqual(positions[9], _mover.Position, 0.0001f);
        }

        [Test]
        public void Seek_Backward_RestoresKeyframeAndResimulates()
        {
            float[] positions = RecordTenSteps();

            _timeline.Seek(8);

            Assert.AreEqual(8, _timeline.CurrentStep);
            // CurrentStep 是「第 8 步执行前」的状态 = 已执行 8 步 = positions[7]
            Assert.AreEqual(positions[7], _mover.Position, 0.0001f, "关键帧（步 6）重模拟到步 8，位置与录制一致");
            Assert.Greater(_mover.RestoreCalls, 0, "经历了关键帧还原");

            _timeline.Seek(2);
            Assert.AreEqual(2, _timeline.CurrentStep);
            Assert.AreEqual(positions[1], _mover.Position, 0.0001f, "回卷到关键帧边界步");
        }

        [Test]
        public void Seek_Forward_ReplaysInputsLive()
        {
            float[] positions = RecordTenSteps();

            _timeline.Seek(3);
            Assert.Greater(_mover.RestoreCalls, 0, "回卷寻址经历关键帧还原");
            int restoreCalls = _mover.RestoreCalls;

            _timeline.Seek(6);

            Assert.AreEqual(6, _timeline.CurrentStep);
            Assert.AreEqual(positions[5], _mover.Position, 0.0001f);
            Assert.AreEqual(restoreCalls, _mover.RestoreCalls, "前向寻址不还原，纯前向重演");
        }

        [Test]
        public void Seek_ClampsOutOfRangeSteps()
        {
            RecordTenSteps();

            _timeline.Seek(-5);
            Assert.AreEqual(0, _timeline.CurrentStep);

            _timeline.Seek(99);
            Assert.AreEqual(10, _timeline.CurrentStep);
        }

        [Test]
        public void Playback_Forward_ReproducesRecordedTrajectory()
        {
            float[] positions = RecordTenSteps();
            _timeline.Seek(0);
            _timeline.Play();

            var seen = new System.Collections.Generic.List<float>();
            for (int i = 0; i < 10; i++)
            {
                _timeline.Advance(STEP);
                seen.Add(_mover.Position);
            }

            for (int i = 0; i < 10; i++)
                Assert.AreEqual(positions[i], seen[i], 0.0001f, $"重演第 {i + 1} 步与录制一致");

            Assert.AreEqual(EReplayState.Paused, _timeline.State, "非循环播放到末尾自动暂停");
            Assert.AreEqual(10, _timeline.CurrentStep);
        }

        [Test]
        public void Playback_Backward_RunsTrajectoryInReverse()
        {
            RecordTenSteps();
            _timeline.Seek(10);
            _timeline.PlaybackSpeed = -1f;
            _timeline.Play();

            for (int i = 0; i < 10; i++) _timeline.Advance(STEP);

            Assert.AreEqual(0, _timeline.CurrentStep);
            Assert.AreEqual(0f, _mover.Position, 0.0001f, "倒放 10 步回到起点状态（第一步执行前）");
            Assert.AreEqual(EReplayState.Paused, _timeline.State, "倒放到起点自动暂停");
        }

        [Test]
        public void Playback_LoopsAtBothEnds()
        {
            float[] positions = RecordTenSteps();
            _timeline.IsLooping = true;
            _timeline.Seek(0);
            _timeline.Play();

            for (int i = 0; i < 12; i++) _timeline.Advance(STEP);

            Assert.AreEqual(EReplayState.Playing, _timeline.State, "循环播放不暂停");
            Assert.AreEqual(2, _timeline.CurrentStep);
            Assert.AreEqual(positions[1], _mover.Position, 0.0001f, "越过末尾回卷后继续重演");
        }

        [Test]
        public void Pause_StopsConsuming_AndAllowsSeek()
        {
            RecordTenSteps();
            _timeline.Seek(0);
            _timeline.Play();
            _timeline.Advance(STEP * 3f);
            _timeline.Pause();

            // 暂停态不接受 Advance（状态机拒绝），也不该有任何隐式推进；寻址仍可用
            InvalidOperationException rejected = Assert.Throws<InvalidOperationException>(
                () => _timeline.Advance(STEP * 5f));
            StringAssert.Contains("Playing", rejected.Message);

            _timeline.Seek(1);
            Assert.AreEqual(1, _timeline.CurrentStep);
            Assert.AreEqual(EReplayState.Paused, _timeline.State);
        }

        [Test]
        public void Dispose_RestoresAutoDrive_AndDropsData()
        {
            RecordTenSteps();

            _timeline.Dispose();

            Assert.AreEqual(EReplayState.Idle, _timeline.State);
            Assert.AreEqual(0, _timeline.Length);
            Assert.AreEqual(EDriveMode.Auto, App.DriveMode, "Dispose 恢复自动驱动");
        }

        [Test]
        public void Dispose_KeepsManualDrive_IfUserChoseIt()
        {
            App.DriveMode = EDriveMode.Manual;
            _timeline.BeginRecord();
            _timeline.RecordStep();
            _timeline.Dispose();

            Assert.AreEqual(EDriveMode.Manual, App.DriveMode, "用户自己切的手动不由时间线收回");
        }

        [Test]
        public void Register_WhileRecording_Throws()
        {
            _timeline.BeginRecord();

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
                () => _timeline.Register(new Mover()));
            StringAssert.Contains("Idle", exception.Message);

            _timeline.EndRecord();
        }

        [Test]
        public void BeginRecord_WithoutDriver_Throws()
        {
            PlayerLoopDriver.ResetForTests(false);

            GameException exception = Assert.Throws<GameException>(() => _timeline.BeginRecord());
            StringAssert.Contains("driver", exception.Message);
        }

        [Test]
        public void RecordStep_OutsideRecording_Throws()
        {
            Assert.Throws<InvalidOperationException>(() => _timeline.RecordStep());

            _timeline.BeginRecord();
            _timeline.EndRecord();
            Assert.Throws<InvalidOperationException>(() => _timeline.RecordStep());
        }

        [Test]
        public void InvalidConstructorArguments_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new ReplayTimeline(0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new ReplayTimeline(0.1f, 0));
        }
    }
}
