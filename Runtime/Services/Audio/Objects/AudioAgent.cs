using System;
using Moirai.Atropos.Timer;
using UnityEngine;
using UnityEngine.Audio;

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 音频代理辅助器：持有单个 <see cref="AudioSource"/>，负责播放状态机、淡入淡出与资源租约生命周期。
    /// </summary>
    /// <remarks>
    /// 热路径状态（音量/循环/跟随/优先级等）在播放时从 <see cref="AudioPlayOptions"/> 拆出缓存，避免整份巨型结构体驻留。 <br />
    /// 同一时刻仅有一个有效 <see cref="CurrentHandle"/>，由句柄注册表 Bind/Release 单点维护，换播/结束时自动解绑。
    /// </remarks>
    public class AudioAgent : IAudioVoiceRef
    {
        private IAudioService _audioHandler;
        private AudioAssetData _audioAssetData;
        private AudioClipCache _clipCache;

        // ===== Clip 缓存取用 —— 租约与条目归缓存，声部只持引用、等待者节点与世代 =====
        private AudioClipCacheEntry _clipCacheEntry;
        private AudioLoadRequest _loadRequest;
        private string _currentPath;
        private EAudioCachePolicy _cachePolicy;
        private Transform _transform;

        // ===== 排队加载 — 字段复用，零分配 =====
        private string _pendingPath;
        private bool _pendingAsync;
        private EAudioCachePolicy _pendingPolicy;
        private bool _hasPendingLoad;

        // ===== 加载世代 — 防止复用后串 clip =====
        // 取消语义契约：异步加载的取消不走路由 CancellationToken，而以世代计数实现——每次新加载递增，
        // 旧续体完成时世代不匹配即自弃（clip 丢弃、句柄不绑定）。语义等价一次性令牌取消，无注册开销；
        // 配合 GameTimeSource 虚拟时钟接缝即可在测试冻结推进。改动时保持「代系即取消」口径。
        private int _loadGeneration;

        // ===== 句柄绑定 =====
        private AudioHandle _currentHandle;

        // 句柄注册表槽位（-1 = 未注册）；由 AudioHandleRegistry.Bind/Release 单点写
        private int _voiceSlot = -1;

        private float _fadeInAt;
        private float _fadeOutStartTime;
        public const float FADEOUT_DEFAULT_DURATION = 0.2f;
        private float _fadeOutDuration;

        // 暂停时挂起的斜坡状态与暂停起点：Unpause 据此回到原状态并把斜坡整体后移
        private EAudioAgentRuntimeState _stateBeforePause = EAudioAgentRuntimeState.Playing;
        private float _pausedAt;

        private float _playDuration;
        private TimerHandle _autoUnSoloOnEnd;
        private UnSoloTimerState _unSoloTimerState;

        /// <summary>计时器契约实例：首次注册自动独奏回执时经容器解析一次并缓存（不调静态门面）。</summary>
        private ITimerService _timer;

        // ===== 热路径播放状态（从 AudioPlayRequest 解出，Update 高频读）=====
        private AudioPlayRequest _hot;
        // 在播 clip 的托管镜像：并发计数/按 clip 遍历按它预过滤，免逐声部原生读（BeginPlayback 写、EnterEndState 清）
        private AudioClip _clip;
        private float _volume = 1f;
        private float _basePitch = AudioGroupConfig.DEFAULT_PITCH;
        private float _fadeInInitialVolume;
        private float _fadeInDuration = 1f;
        private TweenEase _fadeInTweenEase;
        private Transform _attachTarget;
        private bool _loop;
        private bool _persistent;
        private int _priority = 128;
        private AudioMixerGroup _overrideMixerGroup;
        private Vector3 _location;
        private bool _fadeInOnPlay;

        // Solo — 仅 Play 时使用
        private bool _soloSingleTrack;
        private bool _soloAllTracks;
        private bool _autoUnSoloOnEndFlag;
        private EAudioTrack _soloTrack;

        // 冷路径参数（池化实例），clip 到位后应用
        private AudioPlayColdParams _cold;

        private AudioSource _audioSource;
        private AudioSource _recycleSource;
        private AudioMixerGroup _audioMixerGroup;

        private EAudioAgentRuntimeState _audioAgentRuntimeState = EAudioAgentRuntimeState.None;

        #region 公共属性 [PUBLIC PROPERTIES]

        /// <summary>用户定义 ID（用于事件系统按 ID 查找）。</summary>
        public int ID => _hot.Id;

        /// <summary>当前热路径请求（16 字节）。</summary>
        public AudioPlayRequest HotRequest => _hot;

        /// <summary>当前绑定的服务句柄；0 表示未绑定。</summary>
        public AudioHandle CurrentHandle => _currentHandle;

        /// <summary>资源操作句柄。</summary>
        public AudioAssetData AudioAssetData => _audioAssetData;

        /// <summary>音频代理辅助器当前是否空闲。</summary>
        public bool IsFree => _audioAgentRuntimeState == EAudioAgentRuntimeState.None ||
                              _audioAgentRuntimeState == EAudioAgentRuntimeState.End;

        /// <summary>音频代理辅助器播放秒数。</summary>
        public float Duration { get; private set; }

        /// <summary>音频代理辅助器的当前声源（若指定 <see cref="AudioPlayOptions.RecycleAudioSource"/> 则优先使用）。</summary>
        public AudioSource AudioResource => _recycleSource != null ? _recycleSource : _audioSource;

        /// <summary>当前音轨的音高倍率（默认 1）。</summary>
        private float CurrentTrackPitch => _audioHandler?.GetTrackPitch(_hot.Track) ?? AudioGroupConfig.DEFAULT_PITCH;

        /// <summary>
        /// 设置该声部自身的基础音高（不含音轨倍率），并按当前音轨倍率重算实际音高。
        /// </summary>
        public void SetPitch(float basePitch)
        {
            _basePitch = basePitch;
            RefreshTrackPitch();
        }

        /// <summary>
        /// 音轨倍率变化后，按基础音高重算实际音高。
        /// </summary>
        internal void RefreshTrackPitch()
        {
            AudioSource source = AudioResource;
            if (source == null) return;

            source.pitch = _basePitch * CurrentTrackPitch;
        }

        /// <summary>当前优先级（0 最高，255 最低）。用于 Voice Stealing。</summary>
        public int Priority => _priority;

        /// <summary>音频代理辅助器当前音频长度。</summary>
        public float Length
        {
            get
            {
                var source = AudioResource;
                if (source != null && source.clip != null)
                {
                    return source.clip.length;
                }

                return 0;
            }
        }

        /// <summary>音频代理辅助器实例位置。</summary>
        public Vector3 Position
        {
            get => _transform != null ? _transform.position : Vector3.zero;
            set
            {
                if (_transform != null) _transform.position = value;
            }
        }

        /// <summary>当前在播的 clip（无在播为 null）——并发计数与按 clip 遍历经它预过滤，免逐声部原生读。</summary>
        internal AudioClip PlayingClip => _clip;

        /// <summary>音频代理辅助器是否正在播放。</summary>
        internal bool IsPlaying => AudioResource != null && AudioResource.isPlaying;

        /// <summary>音频代理辅助器是否正在暂停。</summary>
        internal bool IsPaused => _audioAgentRuntimeState == EAudioAgentRuntimeState.Pausing;

        /// <summary>音频代理辅助器是否循环。</summary>
        internal bool IsLoop => _loop;

        /// <summary>音频代理辅助器是否持久性。</summary>
        internal bool IsPersistent => _persistent;

        /// <summary>音频代理辅助器的输出混音组。</summary>
        public AudioMixerGroup OutputAudioMixerGroup => _overrideMixerGroup == null ? _audioMixerGroup : _overrideMixerGroup;

        /// <summary>当前异步加载世代。</summary>
        internal int LoadGeneration => _loadGeneration;

        #endregion

        #region 句柄注册表契约 [HANDLE REGISTRY CONTRACT]

        /// <summary>用户定义 ID（句柄注册表反查用，与 <see cref="ID"/> 同值）。</summary>
        int IAudioVoiceRef.UserId => ID;

        /// <summary>声部侧句柄（由注册表 Bind/Release 单点写入，与 <see cref="CurrentHandle"/> 同源）。</summary>
        AudioHandle IAudioVoiceRef.BoundHandle
        {
            get => _currentHandle;
            set => _currentHandle = value;
        }

        /// <summary>注册表槽位（由注册表单点写入；-1 表示未注册）。</summary>
        int IAudioVoiceRef.VoiceSlot
        {
            get => _voiceSlot;
            set => _voiceSlot = value;
        }

        #endregion 句柄注册表契约 [HANDLE REGISTRY CONTRACT]

        #region 句柄绑定 [HANDLE BINDING]

        // 绑定/解绑已收敛至 AudioHandleRegistry.Bind/Release（IAudioVoiceRef.BoundHandle 单点写入）

        /// <summary>
        /// 作废在途加载：递增世代（迟到的缓存回调据此落空）、注销挂起请求、归还缓存引用。
        /// </summary>
        private void InvalidateAsyncLoad()
        {
            _loadGeneration++;
            CancelPendingLoad();
            ReleaseClipCacheEntry();
        }

        /// <summary>
        /// 摘除本声部在条目挂起队列上的等待者。
        /// </summary>
        /// <remarks>
        /// 完成回调派发时 <c>_loadRequest</c> 已先行清空，故只会摘到「声部主动停播/换曲」时仍在途的请求，不会二次归还。
        /// </remarks>
        private void CancelPendingLoad()
        {
            var request = _loadRequest;
            if (request == null) return;

            _loadRequest = null;
            _clipCache?.CancelLoadRequest(request);
        }

        /// <summary>
        /// 进入 End 状态：取消在途加载、释放 Clip 缓存引用、通知 Handler 自动释放句柄。
        /// </summary>
        private void EnterEndState()
        {
            _clip = null;
            InvalidateAsyncLoad();
            _hasPendingLoad = false;
            _pendingPath = null;
            _recycleSource = null;

            if (_cold != null)
            {
                AudioPlayColdParamsPool.Release(_cold);
                _cold = null;
            }

            _audioAgentRuntimeState = EAudioAgentRuntimeState.End;
            _audioHandler?.OnAgentPlaybackEnded(this);
        }

        /// <summary>
        /// 归还在播 clip 的缓存引用；策略为 None 时条目随之释放租约。
        /// </summary>
        private void ReleaseClipCacheEntry()
        {
            var entry = _clipCacheEntry;
            if (entry == null) return;

            _clipCacheEntry = null;
            _clipCache?.Release(entry);
        }

        #endregion 句柄绑定 [HANDLE BINDING]

        #region 服务方法 [SERVICE METHOD]

        /// <summary>
        /// 初始化音频代理辅助器。宿主 GameObject 从 <see cref="AudioAgentHostPool"/> 获取。
        /// </summary>
        /// <param name="audioCategory">音频轨道（类别）。</param>
        /// <param name="index">音频代理辅助器编号。</param>
        public void Init(AudioCategory audioCategory, int index = 0, ITimerService timer = null)
        {
            _timer = timer;
            // 必须绑定创建它的 Handler，不能读全局 AudioService.Backend（隔离实例/测试会串）
            _audioHandler = audioCategory.Handler;
            _clipCache = (_audioHandler as UnityAudioBackend)?.ClipCache;

            string groupName = audioCategory.AudioMixerGroup != null
                ? audioCategory.AudioMixerGroup.name
                : audioCategory.AudioTrack.ToString();

            string hostName = StringUtility.Format("{0} - {1}", groupName, index);
            _audioSource = AudioAgentHostPool.Acquire(audioCategory.InstanceRoot, hostName);
            _transform = _audioSource.transform;

            if (audioCategory.AudioMixerGroup != null)
            {
                _audioMixerGroup = audioCategory.AudioMixerGroup;
            }
            else if (audioCategory.AudioMixer != null)
            {
                string path = StringUtility.Format("Master/{0}/{0} - {1}", groupName, index);
                AudioMixerGroup[] audioMixerGroups = audioCategory.AudioMixer.FindMatchingGroups(path);
                _audioMixerGroup = audioMixerGroups.Length > 0 ? audioMixerGroups[0] : null;
            }
        }

        /// <summary>
        /// 销毁音频代理辅助器。宿主归还 <see cref="AudioAgentHostPool"/> 复用。
        /// </summary>
        public void Destroy()
        {
            InvalidateAsyncLoad();

            if (_audioSource != null)
            {
                AudioAgentHostPool.Release(_audioSource);
                _audioSource = null;
                _transform = null;
            }

            if (_audioAssetData != null)
            {
                AudioAssetData.Dealloc(_audioAssetData);
                _audioAssetData = null;
            }

            _currentHandle = AudioHandle.Invalid;
            _recycleSource = null;
            _audioAgentRuntimeState = EAudioAgentRuntimeState.None;
        }

        /// <summary>
        /// 轮询音频代理辅助器。空闲代理由 Category 跳过。
        /// </summary>
        /// <param name="elapseSeconds">真实流逝时间（未缩放，以秒为单位）——自然结束计时与 AudioSource 实际播放进度对齐。</param>
        public void Update(float elapseSeconds)
        {
            if (_audioAgentRuntimeState == EAudioAgentRuntimeState.Playing ||
                _audioAgentRuntimeState == EAudioAgentRuntimeState.FadingIn)
            {
                if (!_loop && Duration >= _playDuration)
                {
                    Stop(FADEOUT_DEFAULT_DURATION);
                }
                else if (_audioAgentRuntimeState == EAudioAgentRuntimeState.FadingIn)
                {
                    float endTime = _fadeInAt + _fadeInDuration;
                    if (GameTime.unscaledTime <= endTime)
                    {
                        AudioResource.volume = _fadeInTweenEase.Tween(
                            GameTime.unscaledTime, _fadeInAt, endTime,
                            _fadeInInitialVolume, _volume);
                    }
                    else
                    {
                        AudioResource.volume = _volume;
                        _audioAgentRuntimeState = EAudioAgentRuntimeState.Playing;
                    }
                }

                // 跟随目标：赋值世界坐标（勿用 Translate 增量）
                if (_attachTarget != null && AudioResource != null)
                {
                    AudioResource.transform.position = _attachTarget.position;
                }

                Duration += elapseSeconds;
            }
            else if (_audioAgentRuntimeState == EAudioAgentRuntimeState.FadingOut)
            {
                float elapsed = GameTime.unscaledTime - _fadeOutStartTime;
                if (elapsed >= _fadeOutDuration)
                {
                    // 排队请求必须先取走：Stop() → EnterEndState() 会清掉 _hasPendingLoad 与 _pendingPath
                    bool hasQueuedLoad = _hasPendingLoad;
                    string path = _pendingPath;
                    bool bAsync = _pendingAsync;
                    EAudioCachePolicy policy = _pendingPolicy;

                    Stop();

                    if (hasQueuedLoad)
                    {
                        LoadInternal(path, bAsync, policy);
                    }
                }
                else
                {
                    AudioResource.volume = _volume * (1f - elapsed / _fadeOutDuration);
                }
            }
        }

        #endregion 服务方法 [SERVICE METHOD]

        #region 音频控制 [AUDIO CONTROLS]

        /// <summary>
        /// 公开播放入口（完整 Options 兼容层）。
        /// </summary>
        public void Play(AudioClip clip, in AudioPlayOptions options)
        {
            PlayWithOptions(clip, options);
        }

        /// <summary>
        /// 应用完整热/冷参数并播放。
        /// </summary>
        internal void PlayWithOptions(AudioClip clip, in AudioPlayOptions options)
        {
            PlayWithRequest(clip, options.ToRequest(), AudioPlayColdParams.FromOptions(options));
        }

        /// <summary>
        /// 16B 热请求 + 冷参数播放（冷参数所有权转移给 Agent，由 Agent 归还池）。
        /// </summary>
        internal void PlayWithRequest(AudioClip clip, in AudioPlayRequest request, AudioPlayColdParams cold)
        {
            CaptureHotState(request, cold);
            if (_cold != null && !ReferenceEquals(_cold, cold))
            {
                AudioPlayColdParamsPool.Release(_cold);
            }

            _cold = cold;
            BeginPlayback(clip);
        }

        /// <summary>
        /// 从 16B 热请求 + 冷参数解出 Update 所需字段。
        /// </summary>
        private void CaptureHotState(in AudioPlayRequest request, AudioPlayColdParams cold)
        {
            _hot = request;
            _volume = request.Volume;
            _loop = request.Loop;
            _persistent = request.Persistent;
            _priority = request.Priority;
            _fadeInOnPlay = request.FadeInOnPlay;
            _soloSingleTrack = request.SoloSingleTrack;
            _soloAllTracks = request.SoloAllTracks;
            _autoUnSoloOnEndFlag = request.AutoUnSoloOnEnd;
            _soloTrack = request.Track;

            if (cold != null)
            {
                _overrideMixerGroup = cold.AudioGroup;
                _recycleSource = cold.RecycleAudioSource;
                _location = cold.Location;
                _attachTarget = cold.AttachToTransform;
                _fadeInInitialVolume = cold.FadeInInitialVolume;
                _fadeInDuration = cold.FadeInDuration;
                _fadeInTweenEase = cold.FadeInTweenEase;
            }
            else
            {
                _overrideMixerGroup = null;
                _recycleSource = null;
                _location = Vector3.zero;
                _attachTarget = null;
                _fadeInInitialVolume = 0f;
                _fadeInDuration = 1f;
                _fadeInTweenEase = default;
            }
        }

        /// <summary>
        /// 开始播放：冷路径源参数 → 热路径赋值 → Play。
        /// </summary>
        private void BeginPlayback(AudioClip clip)
        {
            if (clip == null)
            {
                EnterEndState();
                return;
            }

            var source = AudioResource;
            if (source == null)
            {
                EnterEndState();
                return;
            }

            if (_currentHandle.IsValid)
            {
                _audioHandler?.StopFadeAudio(_currentHandle);
            }

            if (_autoUnSoloOnEnd.IsValid)
            {
                _autoUnSoloOnEnd.Cancel();
                _autoUnSoloOnEnd = TimerHandle.Invalid;
            }

            if (_cold != null)
            {
                ApplyColdSourceParams(source, _cold);
            }

            _clip = clip;
            _basePitch = _hot.Pitch;
            source.pitch = _basePitch * CurrentTrackPitch;
            source.priority = _hot.Priority;
            source.clip = clip;
            source.loop = _loop;
            source.transform.position = _location;
            source.outputAudioMixerGroup = OutputAudioMixerGroup;
            source.mute = false;

            float initialDelay = _cold != null ? _cold.InitialDelay : 0f;
            float playbackTime = _cold != null ? _cold.PlaybackTime : 0f;
            float playbackDuration = _cold != null ? _cold.PlaybackDuration : 0f;

            if (playbackTime > 0f && clip.length > 0f)
            {
                source.time = Mathf.Min(playbackTime, clip.length - 0.01f);
            }

            // 自然结束计时需包含起播延迟，否则带延迟的音会提前淡出
            _playDuration = playbackDuration > 0f
                ? initialDelay + playbackDuration - playbackTime
                : initialDelay + clip.length - playbackTime;

            _fadeInAt = GameTime.unscaledTime;
            source.volume = _fadeInOnPlay ? _fadeInInitialVolume : _volume;

            if (initialDelay > 0f)
            {
#if UNITY_6000_0_OR_NEWER
                source.PlayDelayed(initialDelay);
#else
                source.Play((ulong)(initialDelay * 44100));
#endif
            }
            else
            {
                source.Play();
            }

            Duration = 0f;
            _audioAgentRuntimeState = _fadeInOnPlay ? EAudioAgentRuntimeState.FadingIn : EAudioAgentRuntimeState.Playing;

            // Solo
            if (_soloSingleTrack)
            {
                MuteAudiosOnTrack(_soloTrack, true);
                source.mute = false;
                if (_autoUnSoloOnEndFlag)
                {
                    // 复用状态对象 + static 回调走 Delay<T>（T:class 约束）——免闭包分配；
                    // 播放与停止路径均先 Cancel 旧句柄再注册，状态字段的覆写不会击穿在途回调的捕获语义
                    UnSoloTimerState state = _unSoloTimerState ??= new UnSoloTimerState();
                    state.Agent = this;
                    state.AllTracks = false;
                    state.Track = _soloTrack;
                    _autoUnSoloOnEnd = EnsureTimer().Delay(_playDuration, static s => s.Agent.UnSoloFromTimer(s), state);
                }
            }
            else if (_soloAllTracks)
            {
                MuteAllAudios(true);
                source.mute = false;
                if (_autoUnSoloOnEndFlag)
                {
                    // 同上：复用状态对象 + static 回调，免闭包分配
                    UnSoloTimerState state = _unSoloTimerState ??= new UnSoloTimerState();
                    state.Agent = this;
                    state.AllTracks = true;
                    _autoUnSoloOnEnd = EnsureTimer().Delay(_playDuration, static s => s.Agent.UnSoloFromTimer(s), state);
                }
            }
        }

        /// <summary>
        /// 应用冷路径 AudioSource 参数。
        /// </summary>
        private static void ApplyColdSourceParams(AudioSource source, AudioPlayColdParams cold)
        {
            var spatial = cold.Spatial;
            source.spatialBlend = spatial.SpatialBlend;
            source.panStereo = spatial.PanStereo;
            source.bypassEffects = spatial.BypassEffects;
            source.bypassListenerEffects = spatial.BypassListenerEffects;
            source.bypassReverbZones = spatial.BypassReverbZones;
            source.reverbZoneMix = spatial.ReverbZoneMix;
            source.dopplerLevel = spatial.DopplerLevel;
            source.spread = spatial.Spread;
            source.rolloffMode = spatial.RolloffMode;
            source.minDistance = spatial.MinDistance;
            source.maxDistance = spatial.MaxDistance;

            if (spatial.UseSpreadCurve) source.SetCustomCurve(AudioSourceCurveType.Spread, spatial.SpreadCurve);
            if (spatial.UseCustomRolloffCurve) source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, spatial.CustomRolloffCurve);
            if (spatial.UseSpatialBlendCurve) source.SetCustomCurve(AudioSourceCurveType.SpatialBlend, spatial.SpatialBlendCurve);
            if (spatial.UseReverbZoneMixCurve) source.SetCustomCurve(AudioSourceCurveType.ReverbZoneMix, spatial.ReverbZoneMixCurve);
        }

        /// <summary>
        /// 加载音频代理辅助器（完整 Options 兼容层）。
        /// </summary>
        /// <param name="path">资源路径。</param>
        /// <param name="options">音频播放选项设置（<see cref="AudioPlayOptions.CachePolicy"/> 决定 clip 留池策略）。</param>
        /// <param name="bAsync">是否异步加载。</param>
        public void Load(string path, in AudioPlayOptions options, bool bAsync)
        {
            LoadWithRequest(path, options.ToRequest(), AudioPlayColdParams.FromOptions(options), bAsync,
                options.CachePolicy);
        }

        /// <summary>
        /// 16B 热请求 + 冷参数路径加载。
        /// </summary>
        internal void LoadWithRequest(string path, in AudioPlayRequest request, AudioPlayColdParams cold, bool bAsync,
            EAudioCachePolicy cachePolicy)
        {
            CaptureHotState(request, cold);
            if (_cold != null && !ReferenceEquals(_cold, cold))
            {
                AudioPlayColdParamsPool.Release(_cold);
            }

            _cold = cold;
            LoadInternal(path, bAsync, cachePolicy);
        }

        /// <summary>
        /// 路径加载入口（Handler 调用）。
        /// </summary>
        internal void LoadWithOptions(string path, in AudioPlayOptions options, bool bAsync)
        {
            Load(path, options, bAsync);
        }

        private void LoadInternal(string path, bool bAsync, EAudioCachePolicy cachePolicy)
        {
            _cachePolicy = cachePolicy;
            _currentPath = path;

            // Loading 与空闲一样可直接改靶：InvalidateAsyncLoad 会把本声部的等待者从条目上摘掉，
            // 在途加载留给其它声部继续用。若改挂到 _hasPendingLoad，本次结果回来后会被排队路径重复起播。
            if (_audioAgentRuntimeState == EAudioAgentRuntimeState.None ||
                _audioAgentRuntimeState == EAudioAgentRuntimeState.End ||
                _audioAgentRuntimeState == EAudioAgentRuntimeState.Loading)
            {
                if (string.IsNullOrEmpty(path)) return;

                // 换曲即作废上一首的在途请求与缓存引用：不作废世代时，旧一代的加载完成会通过校验回来，
                // 把上一首播到已经换曲的声部上。
                InvalidateAsyncLoad();

                if (_clipCache == null)
                {
                    LogUtility.Error("[AudioAgent] Handler {0} provides no clip cache; path playback is unavailable.",
                        _audioHandler?.GetType().Name);
                    EnterEndState();
                    return;
                }

                // 命中已缓存条目时 RequestClip 会同步回调 OnClipReady，故必须先置 Loading
                _audioAgentRuntimeState = EAudioAgentRuntimeState.Loading;
                if (!_clipCache.RequestClip(path, bAsync, cachePolicy, this, _loadGeneration))
                {
                    EnterEndState();
                }
            }
            else
            {
                _pendingPath = path;
                _pendingAsync = bAsync;
                _pendingPolicy = cachePolicy;
                _hasPendingLoad = true;

                if (_audioAgentRuntimeState == EAudioAgentRuntimeState.Playing ||
                    _audioAgentRuntimeState == EAudioAgentRuntimeState.FadingIn)
                {
                    Stop(fadeoutDuration: FADEOUT_DEFAULT_DURATION);
                }

                // 源已自行停播时 Stop() 不会走淡出而是直接收口，EnterEndState 顺带清空排队——
                // 此时按新路径立刻重开，否则这次改靶会被静默丢弃。
                if (_audioAgentRuntimeState == EAudioAgentRuntimeState.End)
                {
                    LoadInternal(path, bAsync, cachePolicy);
                }
            }
        }

        /// <summary>
        /// clip 就绪（缓存回调）。世代或状态不符说明本声部已换曲/已停播，拒绝并让缓存照常留池。
        /// </summary>
        /// <returns>已接管并起播返回 true。</returns>
        internal bool OnClipReady(AudioClipCacheEntry entry, int generation)
        {
            if (_audioAgentRuntimeState != EAudioAgentRuntimeState.Loading || generation != _loadGeneration) return false;

            _loadRequest = null;
            _clipCacheEntry = entry;
            _clipCache.Retain(entry);

            // 兼容视图：句柄包装仍指向本次播放的租约，但 InPool=true 让 Dealloc 不再 Dispose（租约归缓存）
            if (_audioAssetData != null)
            {
                AudioAssetData.Dealloc(_audioAssetData);
            }

            _audioAssetData = AudioAssetData.Alloc(entry.Lease, true);

            BeginPlayback(entry.Clip);
            return true;
        }

        /// <summary>
        /// clip 加载失败（缓存回调）。仅本声部仍在这次加载的世代上时才收口。
        /// </summary>
        internal void OnClipLoadFailed(int generation)
        {
            if (_audioAgentRuntimeState != EAudioAgentRuntimeState.Loading || generation != _loadGeneration) return;

            _loadRequest = null;
            EnterEndState();
        }

        /// <summary>
        /// 登记本声部的挂起等待者，供停播/换曲时原地注销。
        /// </summary>
        internal void SetLoadRequest(AudioLoadRequest request) => _loadRequest = request;

        /// <summary>
        /// 停止播放音频代理辅助器。
        /// </summary>
        /// <param name="fadeoutDuration">音频淡出持续时间。</param>
        public void Stop(float fadeoutDuration = 0f)
        {
            if (fadeoutDuration > 0f && IsPlaying)
            {
                _fadeOutStartTime = GameTime.unscaledTime;
                _fadeOutDuration = fadeoutDuration;
                _audioAgentRuntimeState = EAudioAgentRuntimeState.FadingOut;
            }
            else
            {
                var source = AudioResource;
                if (source != null)
                {
                    source.Stop();
                }

                if (_autoUnSoloOnEnd.IsValid)
                {
                    _autoUnSoloOnEnd.Cancel();
                    _autoUnSoloOnEnd = TimerHandle.Invalid;
                }

                EnterEndState();
            }
        }

        /// <summary>
        /// 暂停音频代理辅助器。淡入/淡出中的音量斜坡一并挂起，恢复后从暂停处继续。
        /// </summary>
        public void Pause()
        {
            if (!IsPlaying) return;

            var state = _audioAgentRuntimeState;
            if (state != EAudioAgentRuntimeState.Playing &&
                state != EAudioAgentRuntimeState.FadingIn &&
                state != EAudioAgentRuntimeState.FadingOut)
            {
                return;
            }

            _stateBeforePause = state;
            _pausedAt = GameTime.unscaledTime;
            _audioAgentRuntimeState = EAudioAgentRuntimeState.Pausing;
            AudioResource.Pause();
        }

        /// <summary>
        /// 取消暂停：回到暂停前的状态（含淡入/淡出），并把斜坡起点整体后移暂停时长。
        /// </summary>
        public void Unpause()
        {
            if (_audioAgentRuntimeState != EAudioAgentRuntimeState.Pausing) return;

            float pausedSeconds = GameTime.unscaledTime - _pausedAt;
            _fadeInAt += pausedSeconds;
            _fadeOutStartTime += pausedSeconds;
            _audioAgentRuntimeState = _stateBeforePause;
            AudioResource.UnPause();
        }

        /// <summary>
        /// 取消淡入。
        /// </summary>
        public void CancelFadeIn()
        {
            if (_audioAgentRuntimeState != EAudioAgentRuntimeState.FadingIn) return;

            _audioAgentRuntimeState = EAudioAgentRuntimeState.Playing;
        }

        #endregion 音频控制 [AUDIO CONTROLS]

        #region 独奏 [SOLO]

        private void MuteAudiosOnTrack(EAudioTrack track, bool mute)
        {
            var categories = _audioHandler.AudioCategories;
            if (categories == null) return;

            for (int i = 0; i < categories.Length; i++)
            {
                var category = categories[i];
                if (category == null || category.AudioTrack != track) continue;

                var agents = category.AudioAgents;
                for (int j = 0; j < agents.Count; j++)
                {
                    var agent = agents[j];
                    if (agent?.AudioResource != null)
                    {
                        agent.AudioResource.mute = mute;
                    }
                }
            }
        }

        private void MuteAllAudios(bool mute)
        {
            var categories = _audioHandler.AudioCategories;
            if (categories == null) return;

            for (int i = 0; i < categories.Length; i++)
            {
                var category = categories[i];
                if (category == null) continue;

                var agents = category.AudioAgents;
                for (int j = 0; j < agents.Count; j++)
                {
                    var agent = agents[j];
                    if (agent?.AudioResource != null)
                    {
                        agent.AudioResource.mute = mute;
                    }
                }
            }
        }

        private void UnSoloFromTimer(UnSoloTimerState state)
        {
            if (state.AllTracks)
            {
                MuteAllAudios(false);
            }
            else
            {
                MuteAudiosOnTrack(state.Track, false);
            }
        }

        /// <summary>
        /// 取计时器契约实例：首次取用时经容器解析一次并缓存（零分配稳态，不调静态门面）。
        /// </summary>
        private ITimerService EnsureTimer()
        {
            return _timer ??= GameServices.GetRequiredService<ITimerService>();
        }

        /// <summary>
        /// 自动解除独奏的定时器状态对象（每 Agent 复用一次实例，消除每次 Solo 起播的闭包分配）。
        /// </summary>
        private sealed class UnSoloTimerState
        {
            public AudioAgent Agent;
            public bool AllTracks;
            public EAudioTrack Track;
        }

        #endregion 独奏 [SOLO]
    }
}
