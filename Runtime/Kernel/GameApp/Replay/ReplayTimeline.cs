using System;
using System.Collections.Generic;

namespace Moirai.Atropos
{
    /// <summary>
    /// 帧时间线：录制参与者的状态快照与每步输入，支持寻址、倒放与循环的重演。
    /// </summary>
    /// <remarks>
    /// 录制把 <see cref="GameApp.DriveMode"/> 切到手动并经 <see cref="GameApp.StepFrame"/> 推进，步长固定； <br />
    /// 回放是确定性重演：向前逐步喂录制输入，向后恢复最近关键帧后拨回可控时钟再前向重模拟。 <br />
    /// 参与者须满足确定性前提（相同状态 + 输入 + 步长 → 相同状态）；非确定性成分（随机数、实时墙钟） <br />
    /// 请在参与者内部做镜像或跳过。本类是编排器，不做状态深拷贝——参与者自管捕获语义。
    /// </remarks>
    public sealed class ReplayTimeline : IDisposable
    {
        #region 关键帧 [KEYFRAME]

        private sealed class Keyframe
        {
            public int Step;
            public double ClockTime;
            public object[] States;
        }

        #endregion

        #region 状态 [STATE]

        private readonly float _stepDelta;
        private readonly int _snapshotInterval;
        private readonly List<IReplayParticipant> _participants = new List<IReplayParticipant>();
        private readonly List<object[]> _inputs = new List<object[]>();
        private readonly List<Keyframe> _keyframes = new List<Keyframe>();

        private EReplayState _state;
        private bool _switchedToManual;
        private double _baseClockTime;
        private int _currentStep;
        private float _playbackSpeed = 1f;
        private bool _isLooping;
        private float _pendingProgress;

        #endregion

        /// <summary>构造帧时间线。</summary>
        /// <param name="stepDelta">每步的非缩放步长（秒），录制与回放共用。</param>
        /// <param name="snapshotInterval">每隔多少步落一份关键帧快照，回卷寻址以它为粒度。</param>
        /// <exception cref="ArgumentOutOfRangeException">步长非正或间隔小于 1。</exception>
        public ReplayTimeline(float stepDelta, int snapshotInterval = 60)
        {
            if (stepDelta <= 0f)
                throw new ArgumentOutOfRangeException(nameof(stepDelta), "ReplayTimeline stepDelta must be > 0.");
            if (snapshotInterval < 1)
                throw new ArgumentOutOfRangeException(nameof(snapshotInterval), "ReplayTimeline snapshotInterval must be >= 1.");

            _stepDelta = stepDelta;
            _snapshotInterval = snapshotInterval;
        }

        #region 查询 [QUERY]

        /// <summary>当前工作阶段。</summary>
        public EReplayState State => _state;

        /// <summary>已录制的步数；Idle 时为 0。合法位置区间是 [0, Length]。</summary>
        public int Length => _inputs.Count;

        /// <summary>当前所处的步位置（该步尚未执行，其输入将在下一步被应用）。</summary>
        public int CurrentStep => _currentStep;

        /// <summary>播放速度；负值为倒放。仅在 Paused 时可改。</summary>
        /// <exception cref="InvalidOperationException">不在 Paused 阶段写入。</exception>
        public float PlaybackSpeed
        {
            get => _playbackSpeed;
            set
            {
                RequireState(EReplayState.Paused, "PlaybackSpeed");
                if (value == 0f)
                    throw new ArgumentOutOfRangeException(nameof(value), "ReplayTimeline playback speed must not be 0.");
                _playbackSpeed = value;
            }
        }

        /// <summary>播放到端点时是否循环回卷（正向到末尾回起点，倒放到起点回末尾）。</summary>
        public bool IsLooping { get => _isLooping; set => _isLooping = value; }

        #endregion

        #region 参与者 [PARTICIPANTS]

        /// <summary>
        /// 注册参与者；只在 <see cref="EReplayState.Idle"/> 允许，保证录制途中成员不漂移。
        /// </summary>
        /// <exception cref="InvalidOperationException">不在 Idle 阶段注册。</exception>
        public void Register(IReplayParticipant participant)
        {
            RequireState(EReplayState.Idle, "Register");
            if (participant == null) throw new ArgumentNullException(nameof(participant));

            _participants.Add(participant);
        }

        /// <summary>
        /// 注销参与者；只在 <see cref="EReplayState.Idle"/> 允许。
        /// </summary>
        /// <returns>是否发生了注销。</returns>
        /// <exception cref="InvalidOperationException">不在 Idle 阶段注销。</exception>
        public bool Unregister(IReplayParticipant participant)
        {
            RequireState(EReplayState.Idle, "Unregister");
            return _participants.Remove(participant);
        }

        #endregion

        #region 录制 [RECORD]

        /// <summary>
        /// 开始录制：切换手动驱动并捕获第 0 步的状态快照。
        /// </summary>
        /// <remarks>
        /// 驱动器离线时抛出——录制依赖可控时钟与 <see cref="GameApp.StepFrame"/>。 <br />
        /// 若本调用把驱动切到手动，<see cref="Dispose"/> 时会切回自动；此前已是手动则保持。
        /// </remarks>
        /// <exception cref="InvalidOperationException">已在录制或播放中重复开始。</exception>
        /// <exception cref="GameException">帧驱动器未启动。</exception>
        public void BeginRecord()
        {
            if (_state != EReplayState.Idle && _state != EReplayState.Paused)
                throw new InvalidOperationException($"ReplayTimeline.BeginRecord is invalid in state {_state}.");
            if (PlayerLoopDriver.IsShutdown)
                throw new GameException("ReplayTimeline.BeginRecord requires the frame driver (GameApp is not running).");

            if (GameApp.DriveMode != EDriveMode.Manual)
            {
                GameApp.DriveMode = EDriveMode.Manual;
                _switchedToManual = true;
            }

            _baseClockTime = GameTime.Handler.UnscaledNow;
            _inputs.Clear();
            _keyframes.Clear();
            _currentStep = 0;
            _pendingProgress = 0f;
            _state = EReplayState.Recording;
            CaptureKeyframe(0);
        }

        /// <summary>
        /// 推进并记录一步：先捕获本步输入，再按步长推进一帧，按间隔落关键帧。
        /// </summary>
        /// <exception cref="InvalidOperationException">不在录制中。</exception>
        public void RecordStep()
        {
            RequireState(EReplayState.Recording, "RecordStep");

            int participantCount = _participants.Count;
            object[] inputs = participantCount > 0 ? new object[participantCount] : Array.Empty<object>();
            for (int i = 0; i < participantCount; i++) inputs[i] = _participants[i].CaptureInput();
            _inputs.Add(inputs);

            GameApp.StepFrame(_stepDelta);
            _currentStep++;

            if (_currentStep % _snapshotInterval == 0) CaptureKeyframe(_currentStep);
        }

        /// <summary>
        /// 结束录制：停在末尾并进入暂停，可寻址或播放。
        /// </summary>
        /// <exception cref="InvalidOperationException">不在录制中。</exception>
        public void EndRecord()
        {
            RequireState(EReplayState.Recording, "EndRecord");
            _state = EReplayState.Paused;
        }

        private void CaptureKeyframe(int step)
        {
            int participantCount = _participants.Count;
            object[] states = participantCount > 0 ? new object[participantCount] : Array.Empty<object>();
            for (int i = 0; i < participantCount; i++) states[i] = _participants[i].CaptureState();

            _keyframes.Add(new Keyframe { Step = step, ClockTime = GameTime.Handler.UnscaledNow, States = states });
        }

        #endregion

        #region 寻址与播放 [SEEK & PLAYBACK]

        /// <summary>
        /// 寻址到指定步：向前逐步重演，向后恢复最近关键帧后重模拟。
        /// </summary>
        /// <remarks>位置被钳到 [0, Length]；重演走真实帧驱动，订户照常被驱动。</remarks>
        /// <exception cref="InvalidOperationException">尚无录制数据。</exception>
        public void Seek(int step)
        {
            RequireRecorded("Seek");
            step = Math.Clamp(step, 0, _inputs.Count);
            if (step == _currentStep) return;

            if (step > _currentStep)
            {
                for (int i = _currentStep; i < step; i++) StepForward(i);
            }
            else
            {
                Keyframe keyframe = FindKeyframe(step);
                for (int i = 0; i < _participants.Count; i++)
                    _participants[i].RestoreState(keyframe.States[i]);

                PlayerLoopDriver.SeekControllableClock(keyframe.ClockTime);
                _currentStep = keyframe.Step;
                for (int i = keyframe.Step; i < step; i++) StepForward(i);
            }
        }

        /// <summary>
        /// 从暂停进入播放。
        /// </summary>
        /// <exception cref="InvalidOperationException">不在 Paused 阶段。</exception>
        public void Play()
        {
            RequireState(EReplayState.Paused, "Play");
            _state = EReplayState.Playing;
        }

        /// <summary>
        /// 暂停播放；可继续寻址或改播放速度。
        /// </summary>
        /// <exception cref="InvalidOperationException">不在 Playing 阶段。</exception>
        public void Pause()
        {
            RequireState(EReplayState.Playing, "Pause");
            _state = EReplayState.Paused;
        }

        /// <summary>
        /// 推进播放：按播放速度换算应走过的步数，正向逐步重演、反向逐格回卷。
        /// </summary>
        /// <remarks>
        /// 播放由持有方泵入时间；落在端点或越过后按 <see cref="IsLooping"/> 回卷或停回暂停。 <br />
        /// 驱动被切离手动时抛 <see cref="GameException"/>（经由 <see cref="GameApp.StepFrame"/>）。
        /// </remarks>
        /// <exception cref="InvalidOperationException">不在 Playing 阶段。</exception>
        public void Advance(float deltaTime)
        {
            RequireState(EReplayState.Playing, "Advance");
            if (_playbackSpeed > 0f) AdvanceForward(deltaTime);
            else AdvanceBackward(deltaTime);
        }

        private void AdvanceForward(float deltaTime)
        {
            _pendingProgress += deltaTime * _playbackSpeed / _stepDelta;

            while (_pendingProgress >= 1f)
            {
                if (_currentStep >= _inputs.Count)
                {
                    if (!_isLooping)
                    {
                        _state = EReplayState.Paused;
                        _pendingProgress = 0f;
                        return;
                    }

                    Seek(0);
                }

                StepForward(_currentStep);
                _pendingProgress -= 1f;
            }

            // 恰好落在末尾也停回暂停：下一次 Advance 不该再要求调用方区分「刚好走完」与「越过后」
            if (!_isLooping && _currentStep >= _inputs.Count)
                _state = EReplayState.Paused;
        }

        private void AdvanceBackward(float deltaTime)
        {
            _pendingProgress -= deltaTime * -_playbackSpeed / _stepDelta;

            while (_pendingProgress <= -1f)
            {
                if (_currentStep <= 0)
                {
                    if (!_isLooping)
                    {
                        _state = EReplayState.Paused;
                        _pendingProgress = 0f;
                        return;
                    }

                    Seek(_inputs.Count);
                }

                Seek(_currentStep - 1);
                _pendingProgress += 1f;
            }

            if (!_isLooping && _currentStep <= 0)
                _state = EReplayState.Paused;
        }

        /// <summary>从当前位置真实推进一步：喂录制输入后按步长驱动一帧。</summary>
        private void StepForward(int step)
        {
            object[] inputs = _inputs[step];
            for (int i = 0; i < _participants.Count; i++) _participants[i].ApplyInput(inputs[i], step);

            GameApp.StepFrame(_stepDelta);
            _currentStep = step + 1;
        }

        /// <summary>取不晚于目标步的最新关键帧。</summary>
        private Keyframe FindKeyframe(int step)
        {
            Keyframe best = _keyframes[0];
            for (int i = 1; i < _keyframes.Count; i++)
            {
                if (_keyframes[i].Step <= step) best = _keyframes[i];
                else break;
            }

            return best;
        }

        #endregion

        #region 释放 [DISPOSE]

        /// <summary>
        /// 释放时间线：丢弃录制数据；若录制时切过手动驱动则恢复自动。
        /// </summary>
        public void Dispose()
        {
            if (_switchedToManual)
            {
                GameApp.DriveMode = EDriveMode.Auto;
                _switchedToManual = false;
            }

            _state = EReplayState.Idle;
            _inputs.Clear();
            _keyframes.Clear();
            _currentStep = 0;
        }

        #endregion

        private void RequireState(EReplayState expected, string operation)
        {
            if (_state != expected)
                throw new InvalidOperationException($"ReplayTimeline.{operation} requires state {expected}, but is {_state}.");
        }

        private void RequireRecorded(string operation)
        {
            if (_state == EReplayState.Idle || _state == EReplayState.Recording)
                throw new InvalidOperationException($"ReplayTimeline.{operation} requires a finished recording, but is {_state}.");
        }
    }
}
