using System;
using System.Collections.Generic;
using Moirai.Atropos.Debugger;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;

namespace Moirai.Atropos.Audio.Middleware
{
    /// <summary>
    /// 中间件音频处理器基类——FMOD / Wwise 共用。
    /// </summary>
    /// <remarks>
    /// 服务后端（<see cref="IAudioService"/> 契约实现）：由容器注册并驱动生命周期，经 <c>GameServices</c> 按契约解析。 <br />
    /// 统一句柄生命周期（<see cref="AudioHandleRegistry{TVoice}"/>）、用户 ID 映射、声部与总线 Fade（<see cref="AudioFadeScheduler"/>）、 <br />
    /// 总线音量/静音/暂停与场景切换清理； <br />
    /// 子类只需提供 <see cref="CreateDefaultBridge"/> 与可选总线路径覆盖。 <br />
    /// 语义与 Unity 后端对齐：暂停轨拦截新播放、<see cref="MasterVolume"/> getter 始终返回未静音值、Master/音轨 Fade 带缓动。 <br />
    /// 不支持 InitialDelay / PlaybackTime / PlaybackDuration / Solo（中间件事件由工程侧编排，自报能力见 <see cref="IAudioService"/> 的后端能力区）。 <br />
    /// 过渡目标走框架内的 <see cref="FadeSink"/>（不直接实现 <c>IAudioFadeTarget</c>）：那条接缝是 <see cref="AudioFadeScheduler"/> 的内部回调面， <br />
    /// 后端插件既不提供也不实现它，把它挂到本公共契约基类的基列表上会让调度器的内部面漏进公共 API。
    /// </remarks>
    [Serializable]
    public abstract class MiddlewareAudioBackend : ServiceBase, IServiceTickable, IAudioService, IServiceDebuggerPanels
    {
        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;

        #region 声部 [VOICE]

        private sealed class Voice : IAudioVoiceRef
        {
            public AudioHandle Handle;

            /// <summary>句柄注册表槽位（-1 = 未注册）；只由注册表写，随 Reset 归位以免复用时带着旧下标。</summary>
            public int Slot = -1;
            public ulong InstanceId;
            public int UserId;
            public string EventPath;
            public float CurrentVolume = 1f;
            public bool Loop;
            public bool Persistent;
            public byte Priority = 128;
            public EAudioTrack Track;
            /// <summary>本声部的基础音高（不含音轨倍率）：Play 写入、<see cref="SetVoicePitch"/> 改写，实时推播按它重算。</summary>
            public float BasePitch = AudioGroupConfig.DEFAULT_PITCH;
            public bool Paused;
            public bool Playing;

            int IAudioVoiceRef.UserId => UserId;

            AudioHandle IAudioVoiceRef.BoundHandle
            {
                get => Handle;
                set => Handle = value;
            }

            int IAudioVoiceRef.VoiceSlot
            {
                get => Slot;
                set => Slot = value;
            }

            /// <summary>
            /// 归还池前复位全部字段，避免脏状态随复用泄漏。
            /// </summary>
            public void Reset()
            {
                Handle = AudioHandle.Invalid;
                Slot = -1;
                InstanceId = 0UL;
                UserId = 0;
                EventPath = null;
                CurrentVolume = 1f;
                Loop = false;
                Persistent = false;
                Priority = 128;
                Track = default;
                BasePitch = AudioGroupConfig.DEFAULT_PITCH;
                Paused = false;
                Playing = false;
            }
        }

        /// <summary>Voice 栈池——Play 热路径零分配（Rent/Return）。</summary>
        [NonSerialized] private readonly Stack<Voice> _voicePool = new Stack<Voice>(16);

        /// <summary>Voice 池当前缓存数量（诊断用，类似句柄注册表 Count）。</summary>
        internal int VoicePoolCount => _voicePool.Count;

        /// <summary>当前注册句柄数（诊断用）。</summary>
        internal int ActiveHandleCount => _handles.Count;

        private Voice RentVoice()
        {
            return _voicePool.Count > 0 ? _voicePool.Pop() : new Voice();
        }

        private void ReturnVoice(Voice voice)
        {
            if (voice == null) return;
            voice.Reset();
            _voicePool.Push(voice);
        }

        /// <summary>
        /// 卸绑全部句柄并把 Voice 归还池（Reset 字段防脏状态随复用泄漏）。
        /// </summary>
        private void ReleaseAllVoicesToPool()
        {
            foreach (var slot in _handles.Slots)
            {
                ReturnVoice(slot.Voice);
            }

            _handles.Clear();
        }

        #endregion 声部 [VOICE]

        [NonSerialized] private IAudioMiddlewareBridge _bridge;
        [NonSerialized] private Transform _instanceRoot;

        // 服务句柄注册表（句柄生成、句柄→Voice、用户 ID 映射、列表池）
        [NonSerialized] private readonly AudioHandleRegistry<Voice> _handles = new AudioHandleRegistry<Voice>();
        [NonSerialized] private readonly Dictionary<AudioHandle, float> _pendingStopAt = new Dictionary<AudioHandle, float>(8);
        // 批量控制与 Tick 回收共用的句柄暂存：先收集再改表，避免遍历中释放句柄；复用以免每帧分配。
        // 用点之间不得嵌套（ReleaseHandle/FadeAudio 都不会再取它，成立）。
        [NonSerialized] private readonly List<AudioHandle> _handleScratch = new List<AudioHandle>(16);

        [NonSerialized] private float _masterVolume = 1f;
        [NonSerialized] private bool _masterMute;
        [NonSerialized] private float[] _trackVolumes;
        [NonSerialized] private bool[] _trackMutes;
        [NonSerialized] private float[] _trackPitches;
        [NonSerialized] private bool[] _pausedTracks;
        // 声部与 Master/音轨总线过渡共用的调度表（按 AudioFadeTarget 区分目标）
        [NonSerialized] internal readonly AudioFadeScheduler _fades = new AudioFadeScheduler();
        // 音轨暂停标记（原基类共享字段，仍在这里的 EnsureTrackArrays 懒建；读写经 AudioBackendPolicy 越界守卫）

        [Header("事件映射表 [Event Map]")]
        [Tooltip("AudioClip → 事件路径。命中即用，不再按 clip.name 推导；未命中回落到推导并提示一次。")]
        [SerializeField] private AudioEventMapping[] m_EventMappings = Array.Empty<AudioEventMapping>();
        [NonSerialized] private Dictionary<AudioClip, string> _eventByClip;
        [NonSerialized] private HashSet<string> _derivedPathWarned;

        /// <summary>默认总线路径，按 EAudioTrack 索引。</summary>
        private static readonly string[] s_DefaultBusPaths =
        {
            "bus:/Sfx", "bus:/UI", "bus:/Music", "bus:/Voice", "bus:/Ambience"
        };

        /// <summary>
        /// 创建默认桥接（子类实现：按 XXX_INSTALLED 选 Native 或 Stub）。
        /// </summary>
        protected abstract IAudioMiddlewareBridge CreateDefaultBridge();

        /// <summary>
        /// 测试接缝：取默认桥实例（懒建，与运行期同一实例）。
        /// </summary>
        /// <remarks>用例需断言默认桥实现了哪些能力接口，而 <see cref="CreateDefaultBridge"/> 为 protected，故开此 internal 窄接缝。</remarks>
        /// <returns>默认中间件桥。</returns>
        internal IAudioMiddlewareBridge Internal_PeekDefaultBridge() => _bridge ??= CreateDefaultBridge();

        /// <summary>
        /// 覆盖总线路径（可选）。默认 bus:/{Track}。
        /// </summary>
        protected virtual string GetBusPath(EAudioTrack track)
        {
            int index = (int)track;
            return index >= 0 && index < s_DefaultBusPaths.Length ? s_DefaultBusPaths[index] : "bus:/Master";
        }

        /// <summary>
        /// 注入自定义桥接（测试）。
        /// </summary>
        public void SetBridge(IAudioMiddlewareBridge bridge) => _bridge = bridge;

        /// <summary>当前桥接。</summary>
        public IAudioMiddlewareBridge Bridge => _bridge;

        private void EnsureTrackArrays()
        {
            if (_trackVolumes != null) return;
            int count = Enum.GetValues(typeof(EAudioTrack)).Length;
            _trackVolumes = new float[count];
            _trackMutes = new bool[count];
            _trackPitches = new float[count];
            _pausedTracks = new bool[count];
            for (int i = 0; i < count; i++)
            {
                _trackVolumes[i] = 1f;
                _trackPitches[i] = AudioGroupConfig.DEFAULT_PITCH;
            }
        }

        #region 处理器属性 [PROPERTIES]

        /// <inheritdoc />
        public AudioMixer AudioMixer => null;

        /// <inheritdoc />
        public Transform InstanceRoot
        {
            get => _instanceRoot;
            set => _instanceRoot = value;
        }

        /// <inheritdoc />
        /// <summary>占位表：中间件按事件路径播放，不需要 clip 租约，这里只保留“已登记”的键集合。</summary>
        private readonly Dictionary<string, object> _assetHandles = new Dictionary<string, object>();
        private System.Collections.ObjectModel.ReadOnlyDictionary<string, object> _assetHandlesView;

        /// <inheritdoc />
        /// <remarks>
        /// 返回包装而非底表：裸 <c>Dictionary</c> 虽以 <c>IReadOnlyDictionary</c> 出现，仍可被 cast 回去改写，
        /// 而包装类型 cast 不回 <c>Dictionary</c>，占位表的外部可写面就此关闭。
        /// </remarks>
        public IReadOnlyDictionary<string, object> AssetHandlePool
            => _assetHandlesView ??= new System.Collections.ObjectModel.ReadOnlyDictionary<string, object>(_assetHandles);

        /// <inheritdoc />
        public AudioCategory[] AudioCategories => Array.Empty<AudioCategory>();

        #endregion 处理器属性 [PROPERTIES]

        #region 音轨状态 [TRACK STATUS]

        // 引擎明确初始化失败过一次（见 OnInit 的 G5 回退）。刻意不等于"_bridge 为 null"：
        // 未初始化是启动中间态，那段时间 getter 必须照实报设置值，否则设置面板在初始化前打开
        // 会把滑杆显示成 0、用户一动就把 0 写回并持久化。
        [NonSerialized] private bool _engineUnavailable;

        /// <inheritdoc />
        /// <remarks>桥接 <c>Initialize</c> 返回 false 即整体禁用，且本次运行内不自愈（恢复要重启进程）。</remarks>
        public bool IsBackendInert => _engineUnavailable;

        /// <inheritdoc />
        public float MasterVolume
        {
            // 与 Unity 后端语义一致：静音只影响实际总线输出，getter 始终返回设置值；
            // 但后端 inert 时整个音量面读 0 写无效（见 IAudioService.IsBackendInert）
            get => _engineUnavailable ? 0f : _masterVolume;
            set
            {
                if (_engineUnavailable) return;
                _masterVolume = Mathf.Clamp01(value);
                ApplyMasterVolume();
            }
        }

        /// <inheritdoc />
        public bool MasterMute
        {
            get => !_engineUnavailable && _masterMute;
            set
            {
                if (_engineUnavailable) return;
                _masterMute = value;
                ApplyMasterVolume();
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ApplyMasterVolume()
            => _bridge?.SetBusVolume("bus:/Master", _masterMute ? 0f : _masterVolume);

        /// <inheritdoc />
        public void SetMasterSettings()
        {
            AudioSettingsPolicy.SaveVolume(AudioSettingsPolicy.MasterVolumeKey, _masterVolume);
            AudioSettingsPolicy.SaveMuted(AudioSettingsPolicy.MasterMutedKey, _masterMute);
        }

        /// <inheritdoc />
        public void LoadMasterSettings()
        {
            _masterMute = AudioSettingsPolicy.LoadMuted(AudioSettingsPolicy.MasterMutedKey);
            // 存量值可能写于上限还是 10 的年代，读回来先落到契约值域
            _masterVolume = AudioSettingsPolicy.LoadVolume(AudioSettingsPolicy.MasterVolumeKey, AudioSettingsPolicy.DefaultVolume);
            ApplyMasterVolume();

            EnsureTrackArrays();
            for (int i = 0; i < _trackVolumes.Length; i++)
            {
                var track = (EAudioTrack)i;
                _trackMutes[i] = AudioSettingsPolicy.LoadMuted(AudioSettingsPolicy.TrackMutedKey(track));
                _trackVolumes[i] = AudioSettingsPolicy.LoadVolume(AudioSettingsPolicy.TrackVolumeKey(track),
                    AudioSettingsPolicy.DefaultVolume);
                ApplyTrackBus(track);
            }
        }

        /// <inheritdoc />
        public void RemoveMasterSetting()
        {
            AudioSettingsPolicy.RemovePair(AudioSettingsPolicy.MasterMutedKey, AudioSettingsPolicy.MasterVolumeKey);
            _masterMute = AudioSettingsPolicy.DefaultMuted;
            _masterVolume = AudioSettingsPolicy.DefaultVolume;
            ApplyMasterVolume();
        }

        /// <inheritdoc />
        public float GetTrackVolume(EAudioTrack track)
        {
            if (_engineUnavailable) return 0f;
            EnsureTrackArrays();
            int index = (int)track;
            return index >= 0 && index < _trackVolumes.Length ? _trackVolumes[index] : 1f;
        }

        /// <inheritdoc />
        public void SetTrackVolume(EAudioTrack track, float volume)
        {
            if (_engineUnavailable) return;
            EnsureTrackArrays();
            int index = (int)track;
            if (index < 0 || index >= _trackVolumes.Length) return;
            _trackVolumes[index] = Mathf.Clamp(volume, 0f, AudioGroupConfig.MAXIMAL_VOLUME);
            ApplyTrackBus(track);
        }

        /// <inheritdoc />
        public float GetTrackPitch(EAudioTrack track)
        {
            if (_engineUnavailable) return AudioGroupConfig.DEFAULT_PITCH;
            EnsureTrackArrays();
            int index = (int)track;
            return index >= 0 && index < _trackPitches.Length ? _trackPitches[index] : AudioGroupConfig.DEFAULT_PITCH;
        }

        /// <inheritdoc />
        /// <remarks>
        /// 倍率本地存档后即时推播：该音轨上仍在播的声部按「各自基础音高 × 新倍率」重算，
        /// 经 <see cref="IAudioMiddlewareBridge.SetInstancePitch"/> 写给原生实例（FMOD setPitch / Wwise Pitch RTPC 都支持实时改）。
        /// </remarks>
        public void SetTrackPitch(EAudioTrack track, float pitch)
        {
            if (_engineUnavailable) return;
            EnsureTrackArrays();
            int index = (int)track;
            if (index < 0 || index >= _trackPitches.Length) return;
            _trackPitches[index] = Mathf.Clamp(pitch, AudioGroupConfig.MINIMAL_PITCH, AudioGroupConfig.MAXIMAL_PITCH);

            if (_bridge == null) return;

            foreach (var slot in _handles.Slots)
            {
                var voice = slot.Voice;
                if (voice == null || !voice.Playing || voice.Track != track) continue;
                _bridge.SetInstancePitch(voice.InstanceId, voice.BasePitch * _trackPitches[index]);
            }
        }

        /// <inheritdoc />
        public bool GetTrackMute(EAudioTrack track)
        {
            if (_engineUnavailable) return false;
            EnsureTrackArrays();
            int index = (int)track;
            return index >= 0 && index < _trackMutes.Length && _trackMutes[index];
        }

        /// <inheritdoc />
        public void SetTrackMute(EAudioTrack track, bool mute)
        {
            if (_engineUnavailable) return;
            EnsureTrackArrays();
            int index = (int)track;
            if (index < 0 || index >= _trackMutes.Length) return;
            _trackMutes[index] = mute;
            ApplyTrackBus(track);
        }

        private void ApplyTrackBus(EAudioTrack track)
        {
            EnsureTrackArrays();
            int index = (int)track;
            // 存的就是 0..1（SetTrackVolume 夹过一次），这里不再偷偷夹第二遍：
            // 上一版正是这个二次夹取让"Unity 能给到 10、中间件只能到 1"的分歧隐身了
            float v = _trackMutes[index] ? 0f : _trackVolumes[index];
            _bridge?.SetBusVolume(GetBusPath(track), v);
        }

        #endregion 音轨状态 [TRACK STATUS]

        #region 服务方法 [SERVICE METHOD]

        /// <summary>
        /// 初始化中间件桥接。由容器在拓扑位驱动。
        /// </summary>
        /// <remarks>容器外直驱（测试沙盒）只做桥接初始化。</remarks>
        protected override void OnInit()
        {
            if (!Application.isPlaying) return;

            _bridge ??= CreateDefaultBridge();

            if (_instanceRoot == null)
            {
                _instanceRoot = new GameObject("[MiddlewareAudio]").transform;
                UnityEngine.Object.DontDestroyOnLoad(_instanceRoot);
            }

            if (_bridge.Initialize(_instanceRoot))
            {
                EnsureTrackArrays();
                SceneManager.sceneLoaded += OnSceneLoaded;
            }
            else
            {
                // 初始化失败即整体禁用并丢弃引用，不留「半初始化」状态：各判空分支退化为静默 no-op
                // （Play 返回 0、Bank/RTPC 空操作、Shutdown 不再触达）。不重试，恢复只在重启进程时发生。
                LogUtility.Error(
                    "[MiddlewareAudio] 桥接初始化失败，本次运行音频已禁用（Play 返回 0、Bank/RTPC 空操作）。" +
                    "请检查 SDK 插件是否导入、*_INSTALLED 宏与 Handler 选择是否成对配置。");
                _bridge = null;
                // 音量面随之转 inert：getter 报 0、写入无效，避免面板在引擎已死时仍显示有效音量。
                _engineUnavailable = true;
            }
        }

        /// <summary>
        /// 关闭中间件处理器。由容器在关闭期驱动（注销/世界收口），或生成 setter 换后端时经条件注销触发。
        /// </summary>
        protected override void OnShutdown()
        {
            // 缓存失效钩子先于平台守卫：槽位记账是生命周期层的事，EditMode/非播放态的世界销毁也要清槽
            // 槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽
            if (State >= EServiceState.ShuttingDown)
            {
                AudioService.InvalidateHandler(this);
            }

            if (!Application.isPlaying) return;

            StopAll(0f);
            AudioVoiceDucking.Reset();
            _fades.Clear();
            _pendingStopAt.Clear();
            // 终态关停：Reset 后丢弃池（实例不再复用），避免留下无主缓存
            ReleaseAllVoicesToPool();
            _voicePool.Clear();

            _bridge?.Shutdown();
            _bridge = null;
            _instanceRoot = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;

            // 门面侧收尾仅容器路径执行（与 OnInit 编排一一对应）；直驱路径按旧 Internal_Shutdown 语义只收后端
            if (Context != null)
            {
                AudioFault.Reset();
                AudioWarnOnce.Reset();
            }
        }

        #region 调试面板 [DEBUGGER PANELS]

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.RegisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.RegisterDebuggerWindow("Profiler/Audio", new AudioServiceDebuggerWindow());
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.UnregisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.UnregisterDebuggerWindow("Profiler/Audio");
        }

        #endregion

        /// <inheritdoc />
        /// <remarks>隔离边界收口在本 handler（与 Unity 后端同一口径）：容器 tick 保护在开发构建下会重抛并打断整轮。</remarks>
        public void Tick(float elapseSeconds, float realElapseSeconds)
        {
            try
            {
                TickCore(elapseSeconds, realElapseSeconds);
            }
            catch (Exception e)
            {
                AudioFault.Report($"{nameof(MiddlewareAudioBackend)}.{nameof(Tick)}", e);
            }
        }

        /// <summary>
        /// 轮询桥接与过渡（异常隔离由 <see cref="Tick"/> 收口）。
        /// </summary>
        private void TickCore(float elapseSeconds, float realElapseSeconds)
        {
            // 不碰 AudioBlockingLoadGate：该门禁强制点在 Unity 后端的路径 Play 上，
            // 中间件按事件路径即时下发、没有同步资源加载可拦，调 Close/Open 只会给出一个并不存在的保证。
            if (_bridge == null) return;
            _bridge.Update(Time.unscaledDeltaTime);
            _fades.Update(GameTime.unscaledTime, Internal_PeekFadeTarget());
            ProcessPendingStops();
            ReleaseFinishedOneshots();

            try
            {
                AudioVoiceDucking.Evaluate(this);
            }
            catch (Exception e)
            {
                AudioFault.Report($"{nameof(MiddlewareAudioBackend)}.{nameof(Tick)}:ducking", e);
            }
        }

        /// <summary>
        /// 音轨上是否有仍在播/暂停中的声部（句柄表实算，不另设计数器）。
        /// </summary>
        public bool HasActiveAudioOn(EAudioTrack track)
        {
            foreach (var slot in _handles.Slots)
            {
                var voice = slot.Voice;
                if (voice != null && voice.Playing && voice.Track == track) return true;
            }

            return false;
        }

        private void ProcessPendingStops()
        {
            if (_pendingStopAt.Count == 0) return;

            float now = GameTime.unscaledTime;
            _handleScratch.Clear();
            foreach (var pending in _pendingStopAt)
            {
                if (now >= pending.Value) _handleScratch.Add(pending.Key);
            }

            if (_handleScratch.Count == 0) return;
            for (int i = 0; i < _handleScratch.Count; i++)
            {
                AudioHandle handle = _handleScratch[i];
                _pendingStopAt.Remove(handle);
                if (_handles.TryGet(handle, out var voice))
                {
                    voice.Playing = false;
                    _bridge?.StopInstance(voice.InstanceId);
                }

                ReleaseHandle(handle);
            }

            _handleScratch.Clear();
        }

        private void ReleaseFinishedOneshots()
        {
            _handleScratch.Clear();
            foreach (var slot in _handles.Slots)
            {
                var voice = slot.Voice;
                // 暂停中的 oneshot 不算播完（否则 Pause 后下一帧即被误回收）
                if (!voice.Playing || voice.Paused || voice.Loop) continue;
                if (_bridge != null && _bridge.IsPlaying(voice.InstanceId)) continue;
                _handleScratch.Add(slot.Handle);
            }

            for (int i = 0; i < _handleScratch.Count; i++)
            {
                AudioHandle handle = _handleScratch[i];
                // 通知桥接清实例映射/发射体（oneshot 自然结束不会走 Stop）
                if (_handles.TryGet(handle, out var voice))
                {
                    voice.Playing = false;
                    _bridge?.StopInstance(voice.InstanceId);
                }

                ReleaseHandle(handle);
            }

            _handleScratch.Clear();
        }

        /// <inheritdoc />
        public void Restart()
        {
            StopAll(0f);
            CleanAudioPool();
            AudioVoiceDucking.Reset();
            _fades.Clear();
            _pendingStopAt.Clear();
            // 可复用重置：归还池供热复用，刻意不 Clear
            ReleaseAllVoicesToPool();
        }

        #endregion 服务方法 [SERVICE METHOD]

        #region 播放音频 [PLAY AUDIO]

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public AudioHandle Play(AudioClip clip, in AudioPlayOptions options)
            => PlayWithRequest(clip, options.ToRequest(), AudioPlayColdParams.FromOptions(options));

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public AudioHandle Play(AudioClip clip, in AudioPlayRequest request, AudioPlayColdParams cold)
            => PlayWithRequest(clip, request, cold);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public AudioHandle Play(string path, in AudioPlayOptions options, bool bAsync)
            => PlayEventPath(path, options.ToRequest(), AudioPlayColdParams.FromOptions(options));

        /// <summary>
        /// 按事件路径 + 16B 热请求播放（中间件推荐入口）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public AudioHandle Play(string eventPath, in AudioPlayRequest request, AudioPlayColdParams cold)
            => PlayEventPath(eventPath, request, cold);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private AudioHandle PlayWithRequest(AudioClip clip, in AudioPlayRequest request, AudioPlayColdParams cold)
            => PlayEventPath(ResolveEventPath(clip), request, cold);

        /// <summary>
        /// 解析 clip 对应的事件路径：先查 <see cref="AudioEventMapping"/> 映射表，未命中才回落按 <c>clip.name</c> 推导并提示一次。
        /// </summary>
        private string ResolveEventPath(AudioClip clip)
        {
            if (clip == null) return null;

            var map = EnsureEventMap();
            if (map != null && map.TryGetValue(clip, out var mapped) && !string.IsNullOrEmpty(mapped))
            {
                return mapped;
            }

            string derived = _bridge != null ? _bridge.GetEventPathFromClip(clip) : null;
            if (string.IsNullOrEmpty(derived)) return null;

            _derivedPathWarned ??= new HashSet<string>(StringComparer.Ordinal);
            if (_derivedPathWarned.Add(clip.name))
            {
                LogUtility.Warning(
                    "[Audio] 事件路径由 clip.name 推导为 {0}；若与音效师的事件名不一致，请在后端的事件映射表里显式登记。", derived);
            }

            return derived;
        }

        private Dictionary<AudioClip, string> EnsureEventMap()
        {
            if (_eventByClip != null) return _eventByClip;
            if (m_EventMappings == null || m_EventMappings.Length == 0) return null;

            var map = new Dictionary<AudioClip, string>(m_EventMappings.Length);
            for (int i = 0; i < m_EventMappings.Length; i++)
            {
                var entry = m_EventMappings[i];
                if (entry == null || entry.Clip == null || string.IsNullOrEmpty(entry.EventPath)) continue;

                if (map.ContainsKey(entry.Clip))
                {
                    LogUtility.Warning("[Audio] 事件映射表里 {0} 重复登记，采用先出现的一条。", entry.Clip.name);
                    continue;
                }

                map.Add(entry.Clip, entry.EventPath);
            }

            _eventByClip = map;
            return map;
        }

        /// <summary>
        /// 映射表变更后需重建缓存（编辑器/热更里改配置时调用）。
        /// </summary>
        public void InvalidateEventMap()
        {
            _eventByClip = null;
            _derivedPathWarned = null;
        }

        /// <summary>
        /// 运行期整体替换事件映射表（读自音效侧导表/配置时使用），并作废已建好的索引。
        /// </summary>
        /// <remarks>会覆盖 Inspector 上配置的条目；传入 null 等价于清空。</remarks>
        public void SetEventMappings(AudioEventMapping[] mappings)
        {
            m_EventMappings = mappings ?? Array.Empty<AudioEventMapping>();
            InvalidateEventMap();
        }

        #region 音效师接入面 [AUTHORING APIS]

        [NonSerialized] private bool _bankApiWarned;
        [NonSerialized] private bool _rtpcApiWarned;

        /// <inheritdoc />
        /// <remarks>
        /// 需要桥接实现 <see cref="IAudioMiddlewareBankControl"/>；未实现时提示一次并返回 false。 <br />
        /// 只有 <see cref="EAudioBankLoadResult.Failed"/> 才告警（同一库一次）——幂等命中与「插件启动时
        /// 自行加载过的 master/Init 库」都是正常路径，报出来只会把真失败淹成噪音。 <br />
        /// 返回 <c>true</c> 仅表示本次调用真的完成了加载。
        /// </remarks>
        public bool LoadBank(string bankPath)
        {
            if (string.IsNullOrEmpty(bankPath) || _bridge == null) return false;

            if (_bridge is not IAudioMiddlewareBankControl banks)
            {
                WarnOnce(ref _bankApiWarned, nameof(IAudioMiddlewareBankControl));
                return false;
            }

            switch (banks.LoadBank(bankPath))
            {
                case EAudioBankLoadResult.Loaded:
                    return true;
                case EAudioBankLoadResult.AlreadyLoaded:
                    return false;
                default:
                    AudioWarnOnce.Warning($"bank:load-failed:{bankPath}",
                        "[Audio] 声音库 {0} 加载失败（路径写错、文件未随包，或引擎未就绪）。该库内的事件在加载成功前不会出声。",
                        bankPath);
                    return false;
            }
        }

        /// <inheritdoc />
        public bool UnloadBank(string bankPath)
        {
            if (string.IsNullOrEmpty(bankPath) || _bridge == null) return false;

            if (_bridge is not IAudioMiddlewareBankControl banks)
            {
                WarnOnce(ref _bankApiWarned, nameof(IAudioMiddlewareBankControl));
                return false;
            }

            return banks.UnloadBank(bankPath);
        }

        /// <inheritdoc />
        /// <remarks><paramref name="handle"/> 为 0 时作用于工程/全局参数，否则定位到该句柄的原生实例。</remarks>
        public void SetRtpc(string name, float value, AudioHandle handle = default)
        {
            if (string.IsNullOrEmpty(name) || _bridge == null) return;

            if (_bridge is not IAudioMiddlewareRtpcControl rtpc)
            {
                WarnOnce(ref _rtpcApiWarned, nameof(IAudioMiddlewareRtpcControl));
                return;
            }

            ulong instanceId = 0UL;
            if (handle != AudioHandle.Invalid)
            {
                if (!_handles.TryGet(handle, out var voice)) return;
                instanceId = voice.InstanceId;
            }

            rtpc.SetRtpc(name, value, instanceId);
        }

        private static void WarnOnce(ref bool warned, string capability)
        {
            if (warned) return;
            warned = true;
            LogUtility.Warning(
                "[Audio] 当前桥接未实现 {0}，相关调用为空操作。换用支持的桥接，或在真 SDK 桥里补上该能力。", capability);
        }

        #endregion 音效师接入面 [AUTHORING APIS]

        private AudioHandle PlayEventPath(string eventPath, in AudioPlayRequest request, AudioPlayColdParams cold)
        {
            // 声部表与句柄注册表无跨线程保护：后台线程里回调 Play 不会立刻崩，
            // 而是留下偶发错音/失联句柄这类线上无法归因的症状，所以开发期直接断言。
            AudioMainThread.AssertMainThread(nameof(PlayEventPath));

            if (_bridge == null || string.IsNullOrEmpty(eventPath))
            {
                AudioPlayColdParamsPool.Release(cold);
                return AudioHandle.Invalid;
            }

            EnsureTrackArrays();
            int trackIndex = (int)request.Track;
            if (trackIndex < 0 || trackIndex >= _pausedTracks.Length || _pausedTracks[trackIndex])
            {
                AudioPlayColdParamsPool.Release(cold);
                return AudioHandle.Invalid;
            }

            float fadeInDuration = cold?.FadeInDuration ?? 0f;
            float fadeInFrom = cold?.FadeInInitialVolume ?? 0f;
            TweenEase fadeInEase = cold?.FadeInTweenEase ?? default;
            Vector3? pos = cold != null && cold.Spatial.SpatialBlend > 0.5f ? cold.Location : (Vector3?)null;
            AudioPlayColdParamsPool.Release(cold);

            ulong instanceId = _bridge.PlayEvent(eventPath, request.Volume, request.Pitch * GetTrackPitch(request.Track), request.Loop, pos);
            if (instanceId == 0UL)
            {
                // SDK 侧播放失败只给一个 0，不留痕就等于线上「这个音效偶尔不响」永远无从归因：
                // 路径写错、所在声音库没加载、工程声部到达上限三类原因都落在这里。
                AudioWarnOnce.Warning($"event:play-failed:{eventPath}",
                    "[Audio] 事件 {0} 播放失败（路径写错、所在声音库未加载，或工程声部已到上限）。", eventPath);
                return AudioHandle.Invalid;
            }

            var voice = RentVoice();
            voice.InstanceId = instanceId;
            voice.UserId = request.Id;
            voice.EventPath = eventPath;
            voice.CurrentVolume = request.FadeInOnPlay ? fadeInFrom : request.Volume;
            voice.Loop = request.Loop;
            voice.Persistent = request.Persistent;
            voice.Priority = request.Priority;
            voice.Track = request.Track;
            voice.BasePitch = request.Pitch;
            voice.Playing = true;

            // 句柄由注册表分配（槽号 + 全局代次），声部侧句柄与槽位都由 Bind 单点写
            AudioHandle handle = _handles.Bind(voice);
            if (handle == AudioHandle.Invalid)
            {
                // 槽位用尽（2^20 个并发声部）：这一声宁可不出，也不留一个没有记账的实例
                _bridge.StopInstance(instanceId);
                ReturnVoice(voice);
                return AudioHandle.Invalid;
            }

            _handles.RegisterUser(handle, request.Id);

            if (request.FadeInOnPlay && fadeInDuration > 0f)
            {
                FadeAudio(handle, fadeInDuration, fadeInFrom, request.Volume, fadeInEase);
            }

            return handle;
        }

        #endregion 播放音频 [PLAY AUDIO]

        #region 音频控制 [AUDIO CONTROLS]

        /// <inheritdoc />
        public void Pause(AudioHandle handle)
        {
            if (_handles.TryGet(handle, out var voice) && voice.Playing)
            {
                voice.Paused = true;
                _bridge?.SetPaused(voice.InstanceId, true);
            }
        }

        /// <inheritdoc />
        public void Unpause(AudioHandle handle)
        {
            if (_handles.TryGet(handle, out var voice) && voice.Paused)
            {
                voice.Paused = false;
                _bridge?.SetPaused(voice.InstanceId, false);
            }
        }

        /// <inheritdoc />
        public void Stop(AudioHandle handle, float fadeoutDuration = 0f)
        {
            if (!_handles.TryGet(handle, out var voice)) return;

            if (fadeoutDuration > 0f && voice.Playing && !voice.Paused)
            {
                FadeAudio(handle, fadeoutDuration, voice.CurrentVolume, 0f, default);
                _pendingStopAt[handle] = GameTime.unscaledTime + fadeoutDuration;
                return;
            }

            voice.Playing = false;
            _bridge?.StopInstance(voice.InstanceId);
            ReleaseHandle(handle);
        }

        /// <inheritdoc />
        /// <remarks>
        /// 中间件无 Unity Agent，按句柄查声部表后直推原生实例：更新基础音高，并把
        /// 「基础音高 × 当前音轨倍率」经 <see cref="IAudioMiddlewareBridge.SetInstancePitch"/> 写给在播实例。
        /// </remarks>
        public void SetVoicePitch(AudioHandle handle, float pitch)
        {
            if (!_handles.TryGet(handle, out var voice)) return;

            voice.BasePitch = pitch;
            if (!voice.Playing || _bridge == null) return;

            _bridge.SetInstancePitch(voice.InstanceId, pitch * GetTrackPitch(voice.Track));
        }

        #endregion 音频控制 [AUDIO CONTROLS]

        #region 获取 [FIND]

        /// <inheritdoc />
        public void ForEachAgentByID(int id, Action<AudioAgent> action)
        {
            // 中间件后端无 Unity AudioSource Agent
        }

        /// <inheritdoc />
        public void ForEachAgentByClip(AudioClip clip, Action<AudioAgent> action)
        {
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ForEachHandleByID(int id, Action<AudioHandle> action)
            => _handles.ForEachHandleByUser(id, action);

        /// <inheritdoc />
        /// <remarks>
        /// 走与 <c>Play(clip, …)</c> 同一条事件路径解析（映射表优先、回落按名推导）：
        /// 直接用桥的推导会把命中映射表的 clip 恒判成 0。
        /// </remarks>
        public int CurrentlyPlayingCount(AudioClip clip)
        {
            string path = ResolveEventPath(clip);
            if (string.IsNullOrEmpty(path)) return 0;

            int count = 0;
            foreach (var slot in _handles.Slots)
            {
                if (slot.Voice.Playing && slot.Voice.EventPath == path) count++;
            }

            return count;
        }

        /// <inheritdoc />
        public AudioAgent GetAgentByHandle(AudioHandle handle) => null;

        /// <inheritdoc />
        public bool IsPlaying(AudioHandle handle)
            => _handles.TryGet(handle, out var voice) && voice.Playing && !voice.Paused;

        /// <inheritdoc />
        public bool IsStopped(AudioHandle handle) => !_handles.IsRegistered(handle);

        /// <inheritdoc />
        public void ReleaseHandle(AudioHandle handle)
        {
            if (handle == AudioHandle.Invalid) return;

            if (_handles.Release(handle, out var voice))
            {
                // Registry.Release 已清 BoundHandle；这里复位后入池，保证 IAudioVoiceRef 绑定语义不外泄
                ReturnVoice(voice);
            }

            _fades.Stop(AudioFadeTarget.ForVoice(handle));
            _pendingStopAt.Remove(handle);
        }

        #endregion 获取 [FIND]

        #region 音轨控制 [TRACK CONTROLS]

        /// <inheritdoc />
        public void PauseTrack(EAudioTrack track)
        {
            EnsureTrackArrays();
            AudioBackendPolicy.SetTrackPaused(_pausedTracks, track, true);

            foreach (var slot in _handles.Slots)
            {
                if (slot.Voice.Track == track) Pause(slot.Handle);
            }
        }

        /// <inheritdoc />
        public void UnpauseTrack(EAudioTrack track)
        {
            EnsureTrackArrays();
            AudioBackendPolicy.SetTrackPaused(_pausedTracks, track, false);

            foreach (var slot in _handles.Slots)
            {
                if (slot.Voice.Track == track) Unpause(slot.Handle);
            }
        }

        /// <inheritdoc />
        public bool IsPaused(EAudioTrack track)
        {
            EnsureTrackArrays();
            return AudioBackendPolicy.IsTrackPaused(_pausedTracks, track);
        }

        /// <inheritdoc />
        public void StopTrack(EAudioTrack track, float fadeoutDuration = 0f)
        {
            _handleScratch.Clear();
            foreach (var slot in _handles.Slots)
            {
                if (slot.Voice.Track == track) _handleScratch.Add(slot.Handle);
            }

            StopCollected(fadeoutDuration);
        }

        #endregion 音轨控制 [TRACK CONTROLS]

        #region 所有音频控制 [ALL AUDIO CONTROLS]

        /// <inheritdoc />
        public void PauseAll()
        {
            foreach (var slot in _handles.Slots) Pause(slot.Handle);
        }

        /// <inheritdoc />
        public void UnpauseAll()
        {
            foreach (var slot in _handles.Slots) Unpause(slot.Handle);
        }

        /// <inheritdoc />
        public void StopAll(float fadeoutDuration = 0f)
        {
            _handleScratch.Clear();
            foreach (var slot in _handles.Slots)
            {
                _handleScratch.Add(slot.Handle);
            }

            StopCollected(fadeoutDuration);
        }

        /// <inheritdoc />
        public void StopAllButPersistent(float fadeoutDuration = 0f)
        {
            _handleScratch.Clear();
            foreach (var slot in _handles.Slots)
            {
                if (!slot.Voice.Persistent) _handleScratch.Add(slot.Handle);
            }

            StopCollected(fadeoutDuration);
        }

        /// <inheritdoc />
        public void StopAllLooping(float fadeoutDuration = 0f)
        {
            _handleScratch.Clear();
            foreach (var slot in _handles.Slots)
            {
                if (slot.Voice.Loop) _handleScratch.Add(slot.Handle);
            }

            StopCollected(fadeoutDuration);
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [SuppressMessage("Performance", "MA6001", Justification = "音频淡入淡出转发冷路径，按次分配非逐帧成本")]
        public void StopByID(int id, float fadeoutDuration = 0f)
        {
            // 冷路径：设置面板/分层替换，lambda 分配可忽略
            _handles.ForEachHandleByUser(id, handle => Stop(handle, fadeoutDuration));
        }

        /// <summary>
        /// 把 <see cref="_handleScratch"/> 里已收集好的句柄逐条停掉并清空。
        /// </summary>
        /// <remarks>收 / 停必须分成两趟：<see cref="Stop"/> 会当场解绑句柄，边枚举槽表边停会跳元素。</remarks>
        private void StopCollected(float fadeoutDuration)
        {
            for (int i = 0; i < _handleScratch.Count; i++)
            {
                Stop(_handleScratch[i], fadeoutDuration);
            }

            _handleScratch.Clear();
        }

        #endregion 所有音频控制 [ALL AUDIO CONTROLS]

        #region 过渡 [FADES]

        /// <inheritdoc />
                // 原基类默认实现落点：共享语义收在 AudioBackendPolicy（this + 自持调度表作参数的组合替代继承）

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void FadeMasterTrack(float duration, float initialVolume = 0f, float finalVolume = 1f, TweenEase tweenEase = default)
            => AudioBackendPolicy.FadeMasterTrack(this, _fades, duration, initialVolume, finalVolume, tweenEase);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void StopFadeMasterTrack() => AudioBackendPolicy.StopFadeBus(_fades, AudioFadeTarget.Master);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void FadeTrack(EAudioTrack track, float duration, float initialVolume = 0f, float finalVolume = 1f, TweenEase tweenEase = default)
            => AudioBackendPolicy.FadeTrack(this, _fades, track, duration, initialVolume, finalVolume, tweenEase);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void StopFadeTrack(EAudioTrack track) => AudioBackendPolicy.StopFadeBus(_fades, AudioFadeTarget.ForTrack(track));

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void StopFadeAudio(AudioHandle handle) => AudioBackendPolicy.StopFadeHandle(_fades, handle);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool SoundIsFadingOut(AudioHandle handle) => AudioBackendPolicy.SoundIsFadingOut(_fades, handle);

        public void FadeAudio(AudioHandle handle, float duration, float initialVolume, float finalVolume, TweenEase tweenEase)
        {
            AudioFadeTarget target = AudioFadeTarget.ForVoice(handle);
            if (duration <= 0f)
            {
                ApplyFadeVolume(target, finalVolume, finished: true);
                return;
            }

            _fades.Stop(target);
            _fades.Add(new AudioFadeState
            {
                Target = target,
                StartTime = GameTime.unscaledTime,
                Duration = duration,
                StartVolume = initialVolume,
                EndVolume = finalVolume,
                Ease = tweenEase,
            });
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [SuppressMessage("Performance", "MA6001", Justification = "音频淡入淡出转发冷路径，按次分配非逐帧成本")]
        public void PlayFadeByID(int id, float duration, float finalVolume, TweenEase ease)
        {
            _handles.ForEachHandleByUser(id, handle =>
            {
                if (!_handles.TryGet(handle, out var voice)) return;
                FadeAudio(handle, duration, voice.CurrentVolume, finalVolume, ease);
            });
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [SuppressMessage("Performance", "MA6001", Justification = "音频淡入淡出转发冷路径，按次分配非逐帧成本")]
        public void StopFadeByID(int id)
            => _handles.ForEachHandleByUser(id, handle => _fades.Stop(AudioFadeTarget.ForVoice(handle)));

        /// <summary>
        /// 过渡目标包装：把 <see cref="AudioFadeScheduler"/> 的内部回调面接进本处理器，不外泄到公共基类的基列表。
        /// </summary>
        /// <remarks>每个处理器实例一个（首帧 Tick 或首条过渡时建，之后复用），供 <c>AudioFadeScheduler</c> 回调。</remarks>
        private sealed class FadeSink : IAudioFadeTarget
        {
            private readonly MiddlewareAudioBackend _owner;

            public FadeSink(MiddlewareAudioBackend owner)
            {
                _owner = owner;
            }

            public bool ApplyFade(AudioFadeTarget target, float volume, bool finished)
                => _owner.ApplyFadeVolume(target, volume, finished);
        }

        [NonSerialized] private FadeSink _fadeSink;

        /// <summary>
        /// 测试接缝：取过渡目标包装（懒建，与运行期同一实例）。
        /// </summary>
        /// <remarks>调度器的 <c>Update</c> 要一个 <c>IAudioFadeTarget</c>；本类不再直接实现它，故开此 internal 窄接缝（同 <br />
        /// <see cref="Internal_PeekDefaultBridge"/> 的口径）。</remarks>
        /// <returns>本处理器的过渡目标。</returns>
        internal IAudioFadeTarget Internal_PeekFadeTarget() => _fadeSink ??= new FadeSink(this);

        /// <summary>
        /// 过渡应用：Master/音轨目标写音量属性（含 Clamp 与总线写入），声部目标经桥接写实例音量。
        /// </summary>
        private bool ApplyFadeVolume(AudioFadeTarget target, float volume, bool finished)
        {
            if (target.Kind == EAudioFadeTargetKind.Master)
            {
                MasterVolume = volume;
                return true;
            }

            if (target.Kind == EAudioFadeTargetKind.Track)
            {
                SetTrackVolume(target.Track, volume);
                return true;
            }

            if (!_handles.TryGet(target.Voice, out var voice)) return false;

            voice.CurrentVolume = volume;
            _bridge?.SetInstanceVolume(voice.InstanceId, volume);
            return true;
        }

        #endregion 过渡 [FADES]

        #region 资源池 [ASSET POOL]

        /// <inheritdoc />
        public void PutInAudioPool(List<string> list)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                string path = list[i];
                if (!string.IsNullOrEmpty(path) && !_assetHandles.ContainsKey(path))
                {
                    _assetHandles.Add(path, path);
                }
            }
        }

        /// <inheritdoc />
        public void RemoveClipFromPool(List<string> list)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                _assetHandles.Remove(list[i]);
            }
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void CleanAudioPool() => _assetHandles.Clear();

        /// <inheritdoc />
        /// <remarks>中间件无 clip 租约；仅登记键值占位。</remarks>
        public bool Preload(string address, EAudioCachePolicy policy = EAudioCachePolicy.Pin)
        {
            if (string.IsNullOrEmpty(address)) return false;
            _assetHandles[address] = address;
            return true;
        }

        /// <inheritdoc />
        public void PreloadAsync(string address, EAudioCachePolicy policy, Action<bool> completed = null)
        {
            completed?.Invoke(Preload(address, policy));
        }

        /// <inheritdoc />
        public bool UnloadClipCache(string address, bool force = false)
        {
            if (string.IsNullOrEmpty(address)) return false;
            return _assetHandles.Remove(address);
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ClearClipCache(bool force = false) => _assetHandles.Clear();

        #endregion 资源池 [ASSET POOL]

        #region 事件 [EVENTS]

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
        {
            if (!AudioBackendPolicy.ShouldStopNonPersistentOnSceneLoad(mode)) return;
            StopAllButPersistent(0.2f);
        }

        #endregion 事件 [EVENTS]
    }
}
