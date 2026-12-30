using UnityEngine.Scripting.APIUpdating;
using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Debugger;
using UnityEngine;

namespace Moirai.Atropos.Timer
{
    /// <summary>
    /// 计时器处理器默认实现：时间轮（按秒）与帧计时（按帧）两条泳道的复合外观（Composite）。
    /// </summary>
    /// <remarks>
    /// 两条泳道各自持有独立的槽位池与句柄命名空间；创建时按语义落到对应引擎，
    /// 句柄操作按 <see cref="TimerHandle.Lane"/> 内嵌泳道号路由，阶段推进与统计调试跨引擎扇出 / 聚合。 <br />
    /// 可在 <see cref="TimerServiceSettings"/> 中替换为自定义实现。
    /// </remarks>
    [Serializable]
    [UnityEngine.Scripting.Preserve]
    [ProviderDisplay(title: "默认计时器", description: "时间轮（按秒）+ 帧计时（按帧）双泳道，槽位容量可配")]
    [MovedFrom(true, "Moirai.Atropos.Timer", "Moirai.Atropos", "DefaultTimerHandler")]
    internal sealed class DefaultTimerBackend : ServiceBase, IServiceTickable, IServiceFixedTickable, IServiceLateTickable, ITimerService, IServiceDebuggerPanels
    {
        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;
        private const int MIN_INITIAL_CAPACITY = 256;
        private const int DEFAULT_WHEEL_CAPACITY = 1024;
        private const int DEFAULT_FRAME_CAPACITY = 256;

        [Min(MIN_INITIAL_CAPACITY)]
        [Tooltip("时间轮（Delay）引擎初始预热的槽位容量。")]
        [SerializeField] private int m_WheelInitialCapacity = DEFAULT_WHEEL_CAPACITY;

        [Min(MIN_INITIAL_CAPACITY)]
        [Tooltip("帧计时（WaitFrame）引擎初始预热的槽位容量；通常远小于时间轮。")]
        [SerializeField] private int m_FrameInitialCapacity = DEFAULT_FRAME_CAPACITY;

        private readonly WheelTimerEngine _wheel = new WheelTimerEngine();
        private readonly FrameTimerEngine _frame = new FrameTimerEngine();

        // 泳道路由表：下标即 TimerLaneKinds.*，OnInit 构造，供句柄按 Lane 路由。
        private ITimerEngine[] _lanes;

        // 跨引擎真实并发峰值：活跃总数仅在创建时上升，故每次创建后采样的最大值即真实峰值。
        private int _peakActiveCount;

        /// <summary>
        /// 处理器初始化。由容器在拓扑位驱动；容器编排（调试面板注册）以 Context 就位为闸随行。
        /// </summary>
        protected override void OnInit()
        {
            _lanes = new ITimerEngine[TimerLaneKinds.Count];
            _lanes[TimerLaneKinds.Wheel] = _wheel;
            _lanes[TimerLaneKinds.Frame] = _frame;
            _peakActiveCount = 0;

            _wheel.Init(Mathf.Max(MIN_INITIAL_CAPACITY, m_WheelInitialCapacity));
            _frame.Init(Mathf.Max(MIN_INITIAL_CAPACITY, m_FrameInitialCapacity));
        }

        protected override void OnShutdown()
        {
            // 槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽
            if (State >= EServiceState.ShuttingDown)
            {
                TimerService.InvalidateHandler(this);
            }
            _wheel.Shutdown();
            _frame.Shutdown();
            // 摘掉路由表：Lane() 见 null 即整体降级，句柄操作不再进入已关停的引擎。
            _lanes = null;
        }

        #region 调试面板 [DEBUGGER PANELS]

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.RegisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.RegisterDebuggerWindow("Profiler/Timer", new TimerServiceDebuggerWindow());
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.UnregisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.UnregisterDebuggerWindow("Profiler/Timer");
        }

        #endregion

        #region 阶段驱动 [PHASE TICK]

        public void Tick(float elapseSeconds, float realElapseSeconds)
        {
            if (_lanes == null)
            {
                return;
            }

            _wheel.Tick();
            _frame.Tick();
        }

        public void FixedTick(float elapseSeconds, float realElapseSeconds)
        {
            if (_lanes == null)
            {
                return;
            }

            _wheel.FixedTick();
            _frame.FixedTick();
        }

        public void LateTick(float elapseSeconds, float realElapseSeconds)
        {
            if (_lanes == null)
            {
                return;
            }

            _wheel.LateTick();
            _frame.LateTick();
        }

        #endregion

        #region 调度注册 [SCHEDULE]

        public TimerHandle Delay(float delaySeconds, Action onComplete, bool isLooped = false,
            bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update)
        {
            TimerHandle handle = _wheel.Delay(delaySeconds, onComplete, isLooped, ignoreTimeScale, phase);
            SampleActivePeak();
            return handle;
        }

        public TimerHandle Delay<T>(float delaySeconds, Action<T> onComplete, T arg, bool isLooped = false,
            bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update) where T : class
        {
            TimerHandle handle = _wheel.Delay(delaySeconds, onComplete, arg, isLooped, ignoreTimeScale, phase);
            SampleActivePeak();
            return handle;
        }

        public TimerHandle Delay(float delaySeconds, Action onComplete, Action<float> onUpdate,
            bool isLooped = false, bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update)
        {
            TimerHandle handle = _wheel.Delay(delaySeconds, onComplete, onUpdate, isLooped, ignoreTimeScale, phase);
            SampleActivePeak();
            return handle;
        }

        public TimerHandle DelayUnsafe(float delaySeconds, in TimerUnsafeBinding onComplete, bool isLooped = false,
            bool ignoreTimeScale = false, TimerPhase phase = TimerPhase.Update)
        {
            TimerHandle handle = _wheel.DelayUnsafe(delaySeconds, onComplete, isLooped, ignoreTimeScale, phase);
            SampleActivePeak();
            return handle;
        }

        public TimerHandle WaitFrame(int frames, Action onComplete, bool isLooped = false,
            TimerPhase phase = TimerPhase.Update)
        {
            TimerHandle handle = _frame.WaitFrame(frames, onComplete, isLooped, phase);
            SampleActivePeak();
            return handle;
        }

        public TimerHandle WaitFrame(int frames, Action<int> onUpdate, bool isLooped = false,
            TimerPhase phase = TimerPhase.Update)
        {
            TimerHandle handle = _frame.WaitFrame(frames, onUpdate, isLooped, phase);
            SampleActivePeak();
            return handle;
        }

        public TimerHandle WaitFrameUnsafe(int frames, in TimerUnsafeBinding onComplete, bool isLooped = false,
            TimerPhase phase = TimerPhase.Update)
        {
            TimerHandle handle = _frame.WaitFrameUnsafe(frames, onComplete, isLooped, phase);
            SampleActivePeak();
            return handle;
        }

        // 活跃总数只在创建后上升、释放时下降，故每次创建采样即可捕获真实并发峰值（避免两引擎峰值相加的高估）。
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void SampleActivePeak()
        {
            int total = _wheel.ActiveCount + _frame.ActiveCount;
            if (total > _peakActiveCount)
            {
                _peakActiveCount = total;
            }
        }

        #endregion

        #region 句柄控制 [HANDLE CONTROL]

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private ITimerEngine Lane(TimerHandle timerHandle)
        {
            ITimerEngine[] lanes = _lanes;
            if (!timerHandle.IsValid || lanes == null)
            {
                return null;
            }

            byte lane = timerHandle.Lane;
            return lane < lanes.Length ? lanes[lane] : null;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Pause(TimerHandle timerHandle)
        {
            Lane(timerHandle)?.Pause(timerHandle);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Resume(TimerHandle timerHandle)
        {
            Lane(timerHandle)?.Resume(timerHandle);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Restart(TimerHandle timerHandle)
        {
            Lane(timerHandle)?.Restart(timerHandle);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Cancel(TimerHandle timerHandle)
        {
            Lane(timerHandle)?.Cancel(timerHandle);
        }

        public void PauseAll()
        {
            if (_lanes == null)
            {
                return;
            }

            _wheel.PauseAll();
            _frame.PauseAll();
        }

        public void ResumeAll()
        {
            if (_lanes == null)
            {
                return;
            }

            _wheel.ResumeAll();
            _frame.ResumeAll();
        }

        public void CancelAll()
        {
            if (_lanes == null)
            {
                return;
            }

            _wheel.CancelAll();
            _frame.CancelAll();
        }

        public UniTask WaitAsync(TimerHandle timerHandle, CancellationToken cancellationToken = default)
        {
            ITimerEngine lane = Lane(timerHandle);
            return lane != null ? lane.WaitAsync(timerHandle, cancellationToken) : UniTask.CompletedTask;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsRunning(TimerHandle timerHandle)
        {
            return Lane(timerHandle)?.IsRunning(timerHandle) ?? false;
        }

        public bool IsDone(TimerHandle timerHandle)
        {
            ITimerEngine lane = Lane(timerHandle);
            return lane == null || lane.IsDone(timerHandle);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetLeftTime(TimerHandle timerHandle)
        {
            return Lane(timerHandle)?.GetLeftTime(timerHandle) ?? 0f;
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int GetLeftFrames(TimerHandle timerHandle)
        {
            return Lane(timerHandle)?.GetLeftFrames(timerHandle) ?? 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetElapsed(TimerHandle timerHandle)
        {
            return Lane(timerHandle)?.GetElapsed(timerHandle) ?? 0f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetDuration(TimerHandle timerHandle)
        {
            return Lane(timerHandle)?.GetDuration(timerHandle) ?? 0f;
        }

        #endregion

        #region 统计 / 调试 [STATS & DEBUG]

        public void GetStatistics(out int activeCount, out int poolCapacity, out int peakActiveCount,
            out int freeCount)
        {
            _wheel.GetStatistics(out int wheelActive, out int wheelCapacity, out _, out int wheelFree);
            _frame.GetStatistics(out int frameActive, out int frameCapacity, out _, out int frameFree);
            activeCount = wheelActive + frameActive;
            poolCapacity = wheelCapacity + frameCapacity;
            peakActiveCount = _peakActiveCount;
            freeCount = wheelFree + frameFree;
        }

        public int GetAllTimers(TimerDebugInfo[] results)
        {
            if (results == null || results.Length == 0)
            {
                return 0;
            }

            int count = _wheel.GetAllTimers(results, 0, results.Length);
            count += _frame.GetAllTimers(results, count, results.Length - count);
            return count;
        }

#if UNITY_EDITOR
        public int GetStaleOneShotTimers(TimerDebugInfo[] results)
        {
            if (results == null || results.Length == 0)
            {
                return 0;
            }

            int count = _wheel.GetStaleOneShotTimers(results, 0, results.Length);
            count += _frame.GetStaleOneShotTimers(results, count, results.Length - count);
            return count;
        }
#endif

        #endregion
    }
}
