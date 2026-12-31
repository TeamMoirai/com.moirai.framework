using System;
using System.Collections.Generic;
using Moirai.Atropos.Asset;
using Moirai.Atropos.Debugger;
using Moirai.Atropos.Timer;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using System.Reflection;
#endif

namespace Moirai.Atropos.Audio
{
    /// <summary>
    /// 基于 Unity 音频系统（<see cref="AudioSource"/>/<see cref="AudioMixer"/>）的默认音频处理器。
    /// </summary>
    /// <remarks>
    /// 服务后端（<see cref="IAudioService"/> 契约实现）：由容器注册并驱动生命周期，经 <c>GameServices</c> 按契约解析； <br />
    /// 句柄生命周期：Play 绑定 → 结束/抢占时 <see cref="OnAgentPlaybackEnded"/> 自动释放，杜绝无界增长与旧句柄别名。 <br />
    /// 句柄注册与音量过渡复用 <see cref="AudioHandleRegistry{TVoice}"/> / <see cref="AudioFadeScheduler"/>， <br />
    /// 与 <see cref="Middleware.MiddlewareAudioBackend"/> 共享同一套语义。
    /// </remarks>
    [Serializable]
    [ServiceDependency(typeof(ITimerService), typeof(IAssetService))]
    [ProviderDisplay(title: "Unity 音频", description: "默认：AudioSource/AudioMixer 直驱，无中间件依赖")]
    internal sealed class UnityAudioBackend : ServiceBase, IServiceTickable, IAudioService, IAudioFadeTarget, IServiceDebuggerPanels
    {
        /// <summary>依赖契约实例（OnInit 经上下文解析，Phase 2 注入互调）。</summary>
        [NonSerialized] private ITimerService _timer;
        [NonSerialized] private IAssetService _assetService;

        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.MID_TIER;

        [NonSerialized] private AudioGroupConfig[] _audioGroupConfigs;
        [NonSerialized] private bool _unityAudioDisabled;

        // 音轨暂停标记（原基类共享字段，数组仍在这里的 Initialize/OnShutdown 建与散；读写经 AudioBackendPolicy 越界守卫）
        [NonSerialized] private bool[] _pausedTracks;
        // 音轨 -> Category 缓存，O(1) 数组直接访问
        [NonSerialized] private AudioCategory[] _categoryCache;
        // 音轨 -> AudioGroupConfig 缓存，O(1) 数组直接访问
        [NonSerialized] private AudioGroupConfig[] _configCache;
        // 服务句柄注册表（句柄生成、句柄→Agent、用户 ID 映射、列表池）
        [NonSerialized] internal readonly AudioHandleRegistry<AudioAgent> _handles = new AudioHandleRegistry<AudioAgent>();
        // Clip 缓存（Lease + LRU + TTL + Pin + lowMemory）——路径播放单一真相源
        [NonSerialized] private readonly AudioClipCache _clipCache = new AudioClipCache();
        // 声部与 Master/音轨总线过渡共用的调度表（按 AudioFadeTarget 区分目标）
        [NonSerialized] internal readonly AudioFadeScheduler _fades = new AudioFadeScheduler();

        [NonSerialized] private AudioMixer _audioMixer;
        /// <inheritdoc />
        public AudioMixer AudioMixer => _audioMixer;

        [NonSerialized] private Transform _instanceRoot;
        // 是否由本后端把 AudioListener 挂起：关停时必须解冻，否则带着后台状态退出会留下全局静音
        [NonSerialized] private bool _pausedByFramework;
        // 前后台切换订阅句柄（OnInit 建立、OnShutdown 摘除；原门面静态债务迁入本后端实例）
        [NonSerialized] private GameApp.Subscription _pauseSubscription;
        /// <inheritdoc />
        public Transform InstanceRoot { get => _instanceRoot; set => _instanceRoot = value; }

        /// <summary>Clip 缓存（Agent 路径加载经此取租约）。</summary>
        internal AudioClipCache ClipCache => _clipCache;

        /// <inheritdoc />
        /// <remarks>Clip 缓存的只读投影；租约由缓存持有，外部无法经此视图改写记账或释放租约。</remarks>
        public IReadOnlyDictionary<string, object> AssetHandlePool => _clipCache.PoolReadOnly;

        #region 后端能力 [BACKEND CAPABILITIES]

        /// <inheritdoc />
        /// <remarks>消费点是 <see cref="AudioAgent"/> 的起播路径：正值走 <c>PlayDelayed</c>，且计入自然结束计时。</remarks>
        public bool SupportsDelayedStart => true;

        /// <inheritdoc />
        /// <remarks>消费点同上：严格大于 0 时用它压掉自然结束点，到点走淡出。</remarks>
        public bool SupportsPlaybackTrim => true;

        /// <inheritdoc />
        /// <remarks>消费点是 <see cref="AudioAgent"/> 的独奏分支：按轨或全轨静音其他音源，并挂自动取消独奏的定时。</remarks>
        public bool SupportsSoloControl => true;

        #endregion 后端能力 [BACKEND CAPABILITIES]

        #region 音轨状态 [TRACK STATUS]

        /// <inheritdoc />
        /// <remarks>即 <c>_unityAudioDisabled</c>：该字段只在 <c>#if UNITY_EDITOR</c> 内被赋值， <br />
        /// 玩家构建里恒 false——表达的是"开发者在编辑器菜单里关了音频"，不是设备故障。</remarks>
        public bool IsBackendInert => _unityAudioDisabled;

        [NonSerialized] private AudioCategory[] _audioCategories;
        /// <inheritdoc />
        public AudioCategory[] AudioCategories => _audioCategories;

        [NonSerialized] private float _volume = 1f;
        /// <inheritdoc />
        public float MasterVolume
        {
            get
            {
                if (_unityAudioDisabled)
                {
                    return 0f;
                }

                return _volume;
            }
            set
            {
                if (_unityAudioDisabled)
                {
                    return;
                }

                // 值域统一在线性 0..1（与中间件后端同一条线）：夹取发生在这里而不是等到写 AudioListener 时，
                // getter 才因此始终能报回"实际生效的那个值"
                float volume = Mathf.Clamp01(value);
                if (Mathf.Approximately(_volume, volume))
                {
                    return;
                }

                _volume = volume;
                ApplyMasterVolume();
            }
        }

        [NonSerialized] private bool _isMuted;
        /// <inheritdoc />
        public bool MasterMute
        {
            get
            {
                if (_unityAudioDisabled)
                {
                    return false;
                }

                return _isMuted;
            }
            set
            {
                if (_unityAudioDisabled || _isMuted == value)
                {
                    return;
                }

                _isMuted = value;
                ApplyMasterVolume();
            }
        }

        /// <inheritdoc />
        public void SetMasterSettings()
        {
            AudioSettingsPolicy.SaveVolume(AudioSettingsPolicy.MasterVolumeKey, _volume);
            AudioSettingsPolicy.SaveMuted(AudioSettingsPolicy.MasterMutedKey, _isMuted);
        }

        /// <inheritdoc />
        public void LoadMasterSettings()
        {
            _isMuted = AudioSettingsPolicy.LoadMuted(AudioSettingsPolicy.MasterMutedKey);
            _volume = AudioSettingsPolicy.LoadVolume(AudioSettingsPolicy.MasterVolumeKey, AudioSettingsPolicy.DefaultVolume);

            ApplyMasterVolume();
        }

        /// <inheritdoc />
        public void RemoveMasterSetting()
        {
            AudioSettingsPolicy.RemovePair(AudioSettingsPolicy.MasterMutedKey, AudioSettingsPolicy.MasterVolumeKey);

            _isMuted = AudioSettingsPolicy.DefaultMuted;
            _volume = AudioSettingsPolicy.DefaultVolume;
            ApplyMasterVolume();
        }

        /// <summary>
        /// 应用主音轨（总音量）音量。<see cref="MasterVolume"/> 的 setter 已保证 0..1，这里不再二次夹取。
        /// </summary>
        private void ApplyMasterVolume()
        {
            AudioListener.volume = _isMuted ? 0f : _volume;
        }

        /// <inheritdoc />
        public float GetTrackVolume(EAudioTrack track)
        {
            if (_unityAudioDisabled) return 0f;
            var config = FindConfig(track);
            return config != null ? config.Volume : 1f;
        }

        /// <inheritdoc />
        public void SetTrackVolume(EAudioTrack track, float volume)
        {
            if (_unityAudioDisabled) return;
            var config = FindConfig(track);
            if (config != null) config.Volume = volume;
        }

        /// <inheritdoc />
        public float GetTrackPitch(EAudioTrack track)
        {
            if (_unityAudioDisabled) return AudioGroupConfig.DEFAULT_PITCH;
            return FindConfig(track)?.Pitch ?? AudioGroupConfig.DEFAULT_PITCH;
        }

        /// <inheritdoc />
        public void SetTrackPitch(EAudioTrack track, float pitch)
        {
            if (_unityAudioDisabled) return;
            var config = FindConfig(track);
            if (config == null) return;

            config.Pitch = pitch;
            ApplyTrackPitch(track);
        }

        /// <summary>
        /// 让指定音轨上正在播放的声部按各自的基础音高新倍率重算音高。
        /// </summary>
        private void ApplyTrackPitch(EAudioTrack track)
        {
            AudioCategory category = FindCategory(track);
            if (category?.AudioAgents == null) return;

            for (int i = 0; i < category.AudioAgents.Count; i++)
            {
                category.AudioAgents[i]?.RefreshTrackPitch();
            }
        }

        /// <inheritdoc />
        public bool GetTrackMute(EAudioTrack track)
        {
            if (_unityAudioDisabled) return false;
            return FindConfig(track)?.Mute ?? false;
        }

        /// <inheritdoc />
        public void SetTrackMute(EAudioTrack track, bool mute)
        {
            if (_unityAudioDisabled) return;
            var config = FindConfig(track);
            if (config != null) config.Mute = mute;
        }

        /// <summary>
        /// 查找音轨配置（未配置的音轨返回 null，而非越界/空引用）。
        /// </summary>
        private AudioGroupConfig FindConfig(EAudioTrack track)
        {
            if (_configCache == null) return null;

            int index = (int)track;
            return index >= 0 && index < _configCache.Length ? _configCache[index] : null;
        }

        #endregion 音轨状态 [TRACK STATUS]

        #region 服务方法 [SERVICE METHOD]

        /// <summary>
        /// 初始化音频处理器。由容器在拓扑位驱动（编排随行：依赖解析、宿主池预热、设置延迟应用、调试面板、前后台订阅）。
        /// </summary>
        /// <remarks>容器外直驱（测试沙盒/编辑器工具）只做后端初始化；编排以 Context 就位为闸。</remarks>
        protected override void OnInit()
        {
            if (!Application.isPlaying) return;

            bool containerDriven = Context != null;
            if (containerDriven)
            {
                _timer = Context.GetRequiredService<ITimerService>();
                _assetService = Context.GetService<IAssetService>();
            }

            Initialize(null, null, null);
            AudioMixController.Initialize(_audioMixer);
            ApplyMixSnapshotSettings();

            if (containerDriven)
            {
                // 预热 AudioSource 宿主栈池（配置在 AudioServiceSettings）
                if (AudioServiceSettings.WarmupAudioHostPool && InstanceRoot != null)
                {
                    AudioAgentHostPool.Warmup(InstanceRoot, AudioServiceSettings.AudioHostWarmupCount);
                }

                // 加载音频设置：初始化当帧写 AudioMixer 不生效，排到下一帧再应用；回调闭包本实例，不经自身门面静态转发
                _timer.WaitFrame(1, ApplySettingsDeferred);

                // 移动端只有 OnApplicationPause 可靠（Focus 在桌面切窗时也会触发，不应据此静音）
                AttachPauseSubscription();
            }

            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        /// <summary>
        /// 延迟应用音频设置（下一帧回调）：与门面静态 LoadSettings 同一取数路径，但闭包本实例，不绕自身门面静态转发。
        /// </summary>
        /// <remarks>初始化当帧写 AudioMixer 不生效，须排到下一帧再应用；经 <see cref="ITimerService"/> 的帧回调驱动（上下文解析的兄弟服务）。</remarks>
        private void ApplySettingsDeferred()
        {
            LoadMasterSettings();

            var categories = AudioCategories;
            if (categories == null) return;

            foreach (var category in categories)
            {
                category?.LoadSettings();
            }
        }
        /// <summary>
        /// 关闭音频处理器。由容器在关闭期驱动（注销/世界收口），或生成 setter 换后端时经条件注销触发。
        /// </summary>
        protected override void OnShutdown()
        {
            // 缓存失效钩子先于平台守卫：槽位记账是生命周期层的事，EditMode/非播放态的世界销毁也要清槽
            // 槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽
            if (State >= EServiceState.ShuttingDown)
            {
                AudioService.InvalidateBackend(this);
            }

            if (!Application.isPlaying) return;

            StopAll(fadeoutDuration: 0f);
            CleanAudioPool();
            _clipCache.Dispose();
            AudioVoiceDucking.Reset();

            // 在后台被退出/关停时要把解冻补上，否则 AudioListener.pause=true 会留给下一个场景或编辑器会话。
            // 无条件复位：pause 也可能被非本框架渠道（测试宿主、编辑器脚本、第三方插件）置位，
            // 幂等写 false 没有代价，漏复位则是跨场景寄生状态。
            AudioListener.pause = false;
            _pausedByFramework = false;
            _fades.Clear();
            _handles.Clear();

            AudioAgentHostPool.Clear();
            AudioPlayColdParamsPool.Clear();

            SceneManager.sceneLoaded -= OnSceneLoaded;

            // 销毁 DDOL 实例根整棵树（含 Category 根）；池中宿主已被 Clear 销毁，活动宿主随树销毁
            if (_instanceRoot != null)
            {
                UnityEngine.Object.Destroy(_instanceRoot.gameObject);
            }

            _instanceRoot = null;
            _audioMixer = null;
            _audioGroupConfigs = null;
            _pausedTracks = null;
            _audioCategories = null;
            _categoryCache = null;
            _configCache = null;

            // 门面侧收尾仅容器路径执行（与 OnInit 编排一一对应）；直驱路径按旧 Internal_Shutdown 语义只收后端
            if (Context != null)
            {
                DetachPauseSubscription();
                AudioMixController.Shutdown();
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
        /// <remarks>隔离边界收口在本 handler：容器 tick 保护在开发构建下会重抛并打断整轮，一条音的异常不该冻住同帧的输入/UI/存档；退避上报使两种构建行为一致且不刷屏。</remarks>
        public void Tick(float elapseSeconds, float realElapseSeconds)
        {
            try
            {
                TickCore(elapseSeconds, realElapseSeconds);
            }
            catch (Exception e)
            {
                AudioFault.Report($"{nameof(UnityAudioBackend)}.{nameof(Tick)}", e);
            }
        }

        /// <summary>
        /// 轮询音轨与手动过渡（异常隔离由 <see cref="Tick"/> 收口）。
        /// </summary>
        private void TickCore(float elapseSeconds, float realElapseSeconds)
        {
            // 首帧后关闭阻塞加载窗口
            AudioBlockingLoadGate.Close();

            var categories = _audioCategories;
            if (categories == null) return;

            // 音频按真实时间播放（AudioSource 不受 timeScale 影响），自然结束计时必须用 unscaled，
            // 否则 timeScale>1 会提前淡出、timeScale=0（暂停）时播完的 agent 悬挂不释放
            for (int i = 0; i < categories.Length; i++)
            {
                categories[i]?.Update(realElapseSeconds);
            }

            _fades.Update(GameTime.unscaledTime, this);

            // 两个清扫型子系统单独隔离：缓存 TTL 扫描或 ducking 判定抛一次，不该带走在播声部的推进
            try
            {
                _clipCache.Tick();
            }
            catch (Exception e)
            {
                AudioFault.Report($"{nameof(UnityAudioBackend)}.{nameof(Tick)}:clipCache", e);
            }

            try
            {
                AudioVoiceDucking.Evaluate(this);
            }
            catch (Exception e)
            {
                AudioFault.Report($"{nameof(UnityAudioBackend)}.{nameof(Tick)}:ducking", e);
            }
        }

        /// <summary>
        /// 前后台切换：冻结/解冻 <see cref="AudioListener"/>，保留各 <see cref="AudioSource"/> 的播放位置。
        /// </summary>
        /// <remarks>
        /// 不用 <c>StopAllButPersistent</c>：后台回来时 BGM/环境音应当从断点继续，而不是被重起或静音。<br />
        /// 淡入淡出按未缩放真实时间推进，因此挂起期间开始的斜坡在恢复时会直接落到目标音量——与"真实时间已经过去"一致，不做补帧。
        /// </remarks>
        public void OnApplicationPaused(bool paused)
        {
            if (_unityAudioDisabled) return;

            AudioListener.pause = paused;
            _pausedByFramework = paused;
        }

        /// <summary>
        /// 建立前后台切换订阅（OnInit 建立、OnShutdown 摘除，生命周期跟随本后端实例）。
        /// </summary>
        /// <remarks>移动端只有 OnApplicationPause 可靠（Focus 在桌面切窗时也会触发，不应据此静音）。</remarks>
        private void AttachPauseSubscription()
            => _pauseSubscription ??= GameApp.AddOnApplicationPauseListener(HandleApplicationPause);

        /// <summary>
        /// 摘除前后台切换订阅（<see cref="GameApp.Subscription.Dispose"/> 幂等）。
        /// </summary>
        private void DetachPauseSubscription()
        {
            _pauseSubscription?.Dispose();
            _pauseSubscription = null;
        }

        /// <summary>
        /// 前后台切换回调：转发给本后端，异常隔离进 <see cref="AudioFault"/>，不打断事件源。
        /// </summary>
        private void HandleApplicationPause(bool paused)
        {
            try
            {
                OnApplicationPaused(paused);
            }
            catch (Exception e)
            {
                AudioFault.Report($"{nameof(HandleApplicationPause)}", e);
            }
        }

        /// <summary>
        /// 音轨上是否有 Agent 未回空闲（含加载中与淡出中——它们马上或仍在出声）。
        /// </summary>
        public bool HasActiveAudioOn(EAudioTrack track)
        {
            var agents = FindCategory(track)?.AudioAgents;
            if (agents == null) return false;

            for (int i = 0; i < agents.Count; i++)
            {
                var agent = agents[i];
                if (agent != null && !agent.IsFree) return true;
            }

            return false;
        }

        /// <inheritdoc />
        public void Restart()
        {
            // 窗口重开要在 disabled 提前返回之前：停过一轮音频再启用时，启动期的同步加载才不会被误判成运行期而改异步
            AudioBlockingLoadGate.Open();
            if (_unityAudioDisabled) return;

            CleanAudioPool();
            AudioVoiceDucking.Reset();

            foreach (var category in AudioCategories)
            {
                if (category == null) continue;

                foreach (var audioAgent in category.AudioAgents)
                {
                    audioAgent?.Destroy();
                }
            }

            _handles.Clear();
            _fades.Clear();

            // 销毁旧实例根整棵树（含 Category 根），避免 Restart 泄漏空壳 GameObject。
            // 已归还栈池的宿主仍挂在旧树下会一并销毁——池 Acquire 的 null 检查会惰性剔除这些失效引用。
            if (_instanceRoot != null)
            {
                UnityEngine.Object.Destroy(_instanceRoot.gameObject);
                _instanceRoot = null;
            }

            Initialize(null, null, _audioGroupConfigs);
        }

        /// <summary>
        /// 初始化音频服务。
        /// </summary>
        internal void Initialize(Transform instanceRoot = null, AudioMixer audioMixer = null, AudioGroupConfig[] audioGroupConfigs = null)
        {
            _instanceRoot = instanceRoot;
            if (_instanceRoot == null)
            {
                _instanceRoot = new GameObject("[AudioService]").transform;
                _instanceRoot.localScale = Vector3.one;
                UnityEngine.Object.DontDestroyOnLoad(_instanceRoot);
            }

#if UNITY_EDITOR
            try
            {
                TypeInfo typeInfo = typeof(UnityEngine.AudioSettings).GetTypeInfo();
                PropertyInfo propertyInfo = typeInfo.GetDeclaredProperty("unityAudioDisabled");
                if (propertyInfo != null)
                {
                    _unityAudioDisabled = (bool)propertyInfo.GetValue(null);
                    if (_unityAudioDisabled)
                    {
                        LogUtility.Warning("[AudioService] Unity Audio Disabled!");
                        return;
                    }
                }
            }
            catch (Exception e)
            {
                LogUtility.Error("[AudioService] Failed to check AudioSettings.unityAudioDisabled via reflection: {0}", e);
            }
#endif

            _audioMixer = audioMixer;
            if (_audioMixer == null)
            {
                _audioMixer = AudioServiceSettings.AudioMixer;
            }

            // 缺 Mixer 不是致命错误（主音量仍走 AudioListener.volume），但音轨音量与静音
            // 全靠 Mixer 上暴露的 {组名}Volume 参数，缺了就是滑杆拉到底也没声音变化——必须显式报一次
            if (_audioMixer == null)
            {
                AudioWarnOnce.Error("unity.mixer-missing",
                    "[AudioService] 未配置 AudioMixer（AudioServiceSettings.AudioMixer 为空）。" +
                    "音轨音量/静音与混音快照将静默无效，仅主音轨 AudioListener.volume 可用。");
            }

            // Clip 缓存：容量/TTL/默认策略来自 Settings，租约来源经窄接缝转发到资源后端
            _clipCache.Configure(
                new AssetClipLeaseSource(_assetService),
                AudioServiceSettings.ClipCacheCapacity,
                AudioServiceSettings.ClipCacheTtl,
                AudioServiceSettings.DefaultClipCachePolicy);

            _audioGroupConfigs = audioGroupConfigs;
            if (_audioGroupConfigs == null)
            {
                _audioGroupConfigs = AudioServiceSettings.AudioGroupConfigs;
            }

            if (_audioGroupConfigs == null)
            {
                LogUtility.Error("[AudioService] AudioGroupConfigs is null.");
                _audioCategories = Array.Empty<AudioCategory>();
                _categoryCache = Array.Empty<AudioCategory>();
                _configCache = Array.Empty<AudioGroupConfig>();
                return;
            }

            int trackCount = _audioGroupConfigs.Length;
            _audioCategories = new AudioCategory[trackCount];

            // 以 EAudioTrack 枚举上界建缓存/暂停表，保证 (int)track 索引安全（配置数可能少于枚举数）
            int enumCount = Enum.GetValues(typeof(EAudioTrack)).Length;
            _pausedTracks = new bool[enumCount];
            _categoryCache = new AudioCategory[enumCount];
            _configCache = new AudioGroupConfig[enumCount];

            // 压实数组：重复音轨拒绝后不留 null 空槽（AudioCategories 公开暴露，外部可能直接遍历）
            var validCategories = new List<AudioCategory>(trackCount);
            for (int i = 0; i < trackCount; i++)
            {
                var config = _audioGroupConfigs[i];

                // 空配置槽跳过（防御序列化数组留空），避免构造期 NRE
                if (config == null)
                {
                    LogUtility.Warning("[AudioService] AudioGroupConfigs[{0}] is null; the slot is ignored.", i);
                    continue;
                }

                int trackIndex = (int)config.AudioTrack;

                // 重复音轨拒绝：后者会覆盖 O(1) 缓存并使前一个 Category 不可达
                if (trackIndex >= 0 && trackIndex < enumCount && _categoryCache[trackIndex] != null)
                {
                    LogUtility.Warning(
                        "[AudioService] Duplicate AudioTrack {0} in AudioGroupConfigs; the later config is ignored.",
                        config.AudioTrack);
                    continue;
                }

                var category = new AudioCategory(this, config, _timer);
                validCategories.Add(category);
                if (trackIndex >= 0 && trackIndex < enumCount)
                {
                    _categoryCache[trackIndex] = category;
                    _configCache[trackIndex] = config;
                }
            }

            _audioCategories = validCategories.ToArray();
        }

        /// <summary>
        /// 应用 <see cref="AudioServiceSettings"/> 中的混音快照映射（状态 → Snapshot + 优先级）。
        /// </summary>
        private static void ApplyMixSnapshotSettings()
        {
            var entries = AudioServiceSettings.MixSnapshots;
            if (entries == null) return;

            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (entry == null || entry.Snapshot == null) continue;
                AudioMixController.RegisterSnapshot(entry.State, entry.Snapshot, entry.Priority);
            }
        }

        #endregion 服务方法 [SERVICE METHOD]

        #region 播放音频 [PLAY AUDIO]

        /// <inheritdoc />
        public AudioHandle Play(AudioClip clip, in AudioPlayOptions options)
        {
            if (_unityAudioDisabled || AudioBackendPolicy.IsTrackPaused(_pausedTracks, options.AudioTrack)) return AudioHandle.Invalid;

            AudioCategory category = FindCategory(options.AudioTrack);
            if (category == null)
            {
                LogUtility.Error("{0} is not found in AudioCategories.", options.AudioTrack);
                return AudioHandle.Invalid;
            }

            AudioAgent audioAgent = category.GetAvailableAgent(
                options.DoNotAutoRecycleIfNotDonePlaying, options.Priority, options.Persistent);
            if (audioAgent == null)
            {
                return AudioHandle.Invalid;
            }

            // 换播前释放旧句柄，防止别名
            ReleaseAgentHandle(audioAgent);

            // 先登记再播放：注册表 Bind 单点写入 Agent 侧句柄与槽位；
            // 立即失败时 EnterEndState → OnAgentPlaybackEnded 能命中映射
            AudioHandle handle = _handles.Bind(audioAgent);
            if (handle == AudioHandle.Invalid) return AudioHandle.Invalid;
            _handles.RegisterUser(handle, options.ID);

            var request = options.ToRequest();
            var cold = AudioPlayColdParams.FromOptions(options);
            audioAgent.PlayWithRequest(clip, request, cold);

            if (audioAgent.IsFree && audioAgent.CurrentHandle == AudioHandle.Invalid)
            {
                return AudioHandle.Invalid;
            }

            return handle;
        }

        /// <inheritdoc />
        public AudioHandle Play(AudioClip clip, in AudioPlayRequest request, AudioPlayColdParams cold)
        {
            if (_unityAudioDisabled || AudioBackendPolicy.IsTrackPaused(_pausedTracks, request.Track))
            {
                AudioPlayColdParamsPool.Release(cold);
                return AudioHandle.Invalid;
            }

            AudioCategory category = FindCategory(request.Track);
            if (category == null)
            {
                LogUtility.Error("{0} is not found in AudioCategories.", request.Track);
                AudioPlayColdParamsPool.Release(cold);
                return AudioHandle.Invalid;
            }

            AudioAgent audioAgent = category.GetAvailableAgent(
                request.DoNotAutoRecycleIfNotDonePlaying, request.Priority, request.Persistent);
            if (audioAgent == null)
            {
                AudioPlayColdParamsPool.Release(cold);
                return AudioHandle.Invalid;
            }

            ReleaseAgentHandle(audioAgent);

            AudioHandle handle = _handles.Bind(audioAgent);
            if (handle == AudioHandle.Invalid)
            {
                // 还没交给 Agent，冷参归我们收
                AudioPlayColdParamsPool.Release(cold);
                return AudioHandle.Invalid;
            }
            _handles.RegisterUser(handle, request.Id);
            audioAgent.PlayWithRequest(clip, request, cold);

            if (audioAgent.IsFree && audioAgent.CurrentHandle == AudioHandle.Invalid)
            {
                return AudioHandle.Invalid;
            }

            return handle;
        }

        /// <inheritdoc />
        public AudioHandle Play(string path, in AudioPlayOptions options, bool bAsync)
        {
            if (_unityAudioDisabled || AudioBackendPolicy.IsTrackPaused(_pausedTracks, options.AudioTrack)) return AudioHandle.Invalid;

            // 物理隔离：启动窗口关闭后阻塞加载强制改异步，防止运行时 IO 卡主线程
            if (!bAsync && !AudioBlockingLoadGate.IsOpen)
            {
                AudioWarnOnce.Warning(
                    "blocking-play",
                    "[AudioService] Play(path, bAsync:false) 在启动窗口关闭后被强制改异步；请用 Preload 做启动期同步加载。");
                bAsync = true;
            }

            AudioCategory category = FindCategory(options.AudioTrack);
            if (category == null)
            {
                LogUtility.Error("{0} is not found in AudioCategories.", options.AudioTrack);
                return AudioHandle.Invalid;
            }

            AudioAgent audioAgent = category.GetAvailableAgent(
                options.DoNotAutoRecycleIfNotDonePlaying, options.Priority, options.Persistent);
            if (audioAgent == null)
            {
                return AudioHandle.Invalid;
            }

            ReleaseAgentHandle(audioAgent);

            AudioHandle handle = _handles.Bind(audioAgent);
            if (handle == AudioHandle.Invalid) return AudioHandle.Invalid;
            _handles.RegisterUser(handle, options.ID);
            audioAgent.LoadWithOptions(path, options, bAsync);

            // 同步加载失败会立刻 End 并自动释放
            if (audioAgent.IsFree && audioAgent.CurrentHandle == AudioHandle.Invalid)
            {
                return AudioHandle.Invalid;
            }

            return handle;
        }

        /// <summary>
        /// 释放 Agent 上仍绑定的旧句柄（换播/抢占前调用）。
        /// </summary>
        private void ReleaseAgentHandle(AudioAgent agent)
        {
            AudioHandle oldHandle = agent.CurrentHandle;
            if (oldHandle != AudioHandle.Invalid)
            {
                ReleaseHandle(oldHandle);
            }
        }

        /// <summary>
        /// Agent 进入 End 时回调——自动释放句柄，防止字典无界增长与旧句柄误用。
        /// </summary>
        public void OnAgentPlaybackEnded(AudioAgent agent)
        {
            if (agent == null) return;

            AudioHandle handle = agent.CurrentHandle;
            if (handle != AudioHandle.Invalid)
            {
                ReleaseHandle(handle);
            }
        }

        #endregion 播放音频 [PLAY AUDIO]

        #region 音频控制 [AUDIO CONTROLS]

        /// <inheritdoc />
        public void Pause(AudioHandle handle)
        {
            if (_unityAudioDisabled) return;
            if (TryGetBoundAgent(handle, out var agent) && agent.IsPlaying)
                agent.Pause();
        }

        /// <inheritdoc />
        public void Unpause(AudioHandle handle)
        {
            if (_unityAudioDisabled) return;
            if (TryGetBoundAgent(handle, out var agent) && agent.IsPaused)
                agent.Unpause();
        }

        /// <inheritdoc />
        public void Stop(AudioHandle handle, float fadeoutDuration = 0)
        {
            if (_unityAudioDisabled) return;

            if (!TryGetBoundAgent(handle, out var agent))
            {
                ReleaseHandle(handle);
                return;
            }

            // 已 Free：直接清句柄，避免字典残留
            if (agent.IsFree)
            {
                ReleaseHandle(handle);
                return;
            }

            // Stop 的内部淡出接管音量：先清掉调度器在同句柄上的手动过渡，避免双写
            _fades.Stop(AudioFadeTarget.ForVoice(handle));
            agent.Stop(fadeoutDuration);
        }

        #endregion 音频控制 [AUDIO CONTROLS]

        #region 获取 [FIND]

        /// <inheritdoc />
        public void ForEachAgentByID(int id, Action<AudioAgent> action)
        {
            var categories = _audioCategories;
            if (categories == null || action == null) return;

            for (int i = 0; i < categories.Length; i++)
            {
                var agents = categories[i]?.AudioAgents;
                if (agents == null) continue;

                for (int j = 0; j < agents.Count; j++)
                {
                    var agent = agents[j];
                    if (agent != null && agent.ID == id)
                        action(agent);
                }
            }
        }

        /// <inheritdoc />
        public void ForEachAgentByClip(AudioClip clip, Action<AudioAgent> action)
        {
            if (clip == null || action == null) return;

            var categories = _audioCategories;
            if (categories == null) return;

            for (int i = 0; i < categories.Length; i++)
            {
                var agents = categories[i]?.AudioAgents;
                if (agents == null) continue;

                for (int j = 0; j < agents.Count; j++)
                {
                    var agent = agents[j];
                    // 托管镜像预过滤：clip 命中前不碰原生属性，按 clip 遍历零原生读
                    if (agent != null && agent.PlayingClip == clip && agent.AudioResource != null)
                        action(agent);
                }
            }
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ForEachHandleByID(int id, Action<AudioHandle> action)
            => _handles.ForEachHandleByUser(id, action);

        /// <inheritdoc />
        public int CurrentlyPlayingCount(AudioClip clip)
        {
            if (clip == null) return 0;

            int count = 0;
            var categories = _audioCategories;
            if (categories == null) return 0;

            for (int i = 0; i < categories.Length; i++)
            {
                var agents = categories[i]?.AudioAgents;
                if (agents == null) continue;

                for (int j = 0; j < agents.Count; j++)
                {
                    var agent = agents[j];
                    // 托管镜像预过滤：clip 命中前不碰原生属性，整表扫描从 2N 次原生读降为命中数×1
                    if (agent != null &&
                        agent.PlayingClip == clip &&
                        agent.AudioResource != null &&
                        agent.AudioResource.isPlaying)
                        count++;
                }
            }
            return count;
        }

        /// <inheritdoc />
        public AudioAgent GetAgentByHandle(AudioHandle handle)
        {
            // 世代校验：句柄必须仍是 Agent 当前绑定值
            return _handles.TryGet(handle, out var agent) && agent.CurrentHandle == handle ? agent : null;
        }

        private bool TryGetBoundAgent(AudioHandle handle, out AudioAgent agent)
        {
            agent = GetAgentByHandle(handle);
            return agent != null;
        }

        /// <inheritdoc />
        public bool IsPlaying(AudioHandle handle)
        {
            var agent = GetAgentByHandle(handle);
            return agent != null && agent.IsPlaying;
        }

        /// <inheritdoc />
        public bool IsStopped(AudioHandle handle)
        {
            var agent = GetAgentByHandle(handle);
            return agent == null || agent.IsFree;
        }

        /// <inheritdoc />
        public void ReleaseHandle(AudioHandle handle)
        {
            if (handle == AudioHandle.Invalid) return;

            // 注册表 Release 单点解除映射与 Agent 侧绑定
            _handles.Release(handle, out _);
            _fades.Stop(AudioFadeTarget.ForVoice(handle));
        }

        /// <summary>
        /// 查找指定音轨的 AudioCategory。
        /// </summary>
        private AudioCategory FindCategory(EAudioTrack track)
        {
            if (_categoryCache == null) return null;
            int index = (int)track;
            return index >= 0 && index < _categoryCache.Length ? _categoryCache[index] : null;
        }

        #endregion 获取 [FIND]

        #region 音轨控制 [TRACK CONTROLS]

        /// <inheritdoc />
        public void PauseTrack(EAudioTrack track)
        {
            if (_unityAudioDisabled) return;

            AudioBackendPolicy.SetTrackPaused(_pausedTracks, track, true);
            FindCategory(track)?.PauseAll();
        }

        /// <inheritdoc />
        public void UnpauseTrack(EAudioTrack track)
        {
            if (_unityAudioDisabled) return;

            AudioBackendPolicy.SetTrackPaused(_pausedTracks, track, false);
            FindCategory(track)?.UnpauseAll();
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsPaused(EAudioTrack track) => AudioBackendPolicy.IsTrackPaused(_pausedTracks, track);

        /// <inheritdoc />
        public void StopTrack(EAudioTrack track, float fadeoutDuration)
        {
            if (_unityAudioDisabled) return;

            FindCategory(track)?.StopAll(fadeoutDuration);
        }

        #endregion 音轨控制 [TRACK CONTROLS]

        #region 所有音频控制 [ALL AUDIO CONTROLS]

        /// <inheritdoc />
        public void PauseAll()
        {
            if (_unityAudioDisabled) return;

            var categories = _audioCategories;
            if (categories == null) return;
            for (int i = 0; i < categories.Length; i++)
            {
                categories[i]?.PauseAll();
            }
        }

        /// <inheritdoc />
        public void UnpauseAll()
        {
            if (_unityAudioDisabled) return;

            var categories = _audioCategories;
            if (categories == null) return;
            for (int i = 0; i < categories.Length; i++)
            {
                categories[i]?.UnpauseAll();
            }
        }

        /// <inheritdoc />
        public void StopAll(float fadeoutDuration = 0)
        {
            if (_unityAudioDisabled) return;

            var categories = _audioCategories;
            if (categories == null) return;
            for (int i = 0; i < categories.Length; i++)
            {
                categories[i]?.StopAll(fadeoutDuration);
            }
        }

        /// <inheritdoc />
        public void StopAllButPersistent(float fadeoutDuration = 0)
        {
            if (_unityAudioDisabled) return;

            var categories = _audioCategories;
            if (categories == null) return;
            for (int i = 0; i < categories.Length; i++)
            {
                categories[i]?.StopAllButPersistent(fadeoutDuration);
            }
        }

        /// <inheritdoc />
        public void StopAllLooping(float fadeoutDuration = 0)
        {
            if (_unityAudioDisabled) return;

            var categories = _audioCategories;
            if (categories == null) return;
            for (int i = 0; i < categories.Length; i++)
            {
                categories[i]?.StopAllLooping(fadeoutDuration);
            }
        }

        /// <inheritdoc />
        [SuppressMessage("Performance", "MA6001", Justification = "音频淡入淡出转发冷路径，按次分配非逐帧成本")]
        public void StopByID(int id, float fadeoutDuration = 0f)
        {
            if (_unityAudioDisabled) return;
            // 冷路径：分层替换/UI；注册表快照迭代保证 Stop 内释放句柄不跳元素
            _handles.ForEachHandleByUser(id, handle => Stop(handle, fadeoutDuration));
        }

        #endregion 所有音频控制 [ALL AUDIO CONTROLS]

        #region 过渡 [FADES]

        /// <inheritdoc />
                // 原基类默认实现落点：共享语义收在 AudioBackendPolicy（this + 自持调度表作参数的组合替代继承）

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetVoicePitch(AudioHandle handle, float pitch) => AudioBackendPolicy.SetVoicePitch(this, handle, pitch);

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
            // 调度器接管音量：取消 Agent 内部淡入状态机，避免同句柄双写
            GetAgentByHandle(handle)?.CancelFadeIn();

            if (duration <= 0f)
            {
                var agent = GetAgentByHandle(handle);
                if (agent != null && agent.AudioResource != null)
                    agent.AudioResource.volume = finalVolume;
                return;
            }

            AudioFadeTarget target = AudioFadeTarget.ForVoice(handle);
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
            // 冷路径：UI 淡入淡出
            _handles.ForEachHandleByUser(id, handle =>
            {
                var agent = GetAgentByHandle(handle);
                if (agent == null || agent.AudioResource == null) return;
                agent.CancelFadeIn();
                FadeAudio(handle, duration, agent.AudioResource.volume, finalVolume, ease);
            });
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [SuppressMessage("Performance", "MA6001", Justification = "音频淡入淡出转发冷路径，按次分配非逐帧成本")]
        public void StopFadeByID(int id)
            => _handles.ForEachHandleByUser(id, handle => _fades.Stop(AudioFadeTarget.ForVoice(handle)));

        /// <summary>
        /// 过渡应用：Master/音轨目标写音量属性（含 Clamp 与 Mixer/总线写入），声部目标写 AudioSource 音量。
        /// </summary>
        bool IAudioFadeTarget.ApplyFade(AudioFadeTarget target, float volume, bool finished)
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

            var agent = GetAgentByHandle(target.Voice);
            if (agent == null || agent.AudioResource == null)
            {
                // 句柄已释放 → 丢弃该过渡
                return false;
            }

            agent.AudioResource.volume = volume;
            return true;
        }

        #endregion 过渡 [FADES]

        #region 资源池 [ASSET POOL]

        /// <inheritdoc />
        /// <remarks>预加载 = Pin 常驻进 Clip 缓存。</remarks>
        public void PutInAudioPool(List<string> list)
        {
            if (_unityAudioDisabled || list == null) return;

            for (int i = 0; i < list.Count; i++)
            {
                string path = list[i];
                if (!string.IsNullOrEmpty(path))
                {
                    _clipCache.Preload(path, EAudioCachePolicy.Pin);
                }
            }
        }

        /// <inheritdoc />
        public void RemoveClipFromPool(List<string> list)
        {
            if (_unityAudioDisabled || list == null) return;

            for (int i = 0; i < list.Count; i++)
            {
                _clipCache.Unload(list[i], force: true);
            }
        }

        /// <inheritdoc />
        public void CleanAudioPool()
        {
            if (_unityAudioDisabled) return;
            _clipCache.ClearCache(force: true);
        }

        /// <inheritdoc />
        public bool Preload(string address, EAudioCachePolicy policy = EAudioCachePolicy.Pin)
            => !_unityAudioDisabled && _clipCache.Preload(address, policy);

        /// <inheritdoc />
        public void PreloadAsync(string address, EAudioCachePolicy policy, Action<bool> completed = null)
        {
            if (_unityAudioDisabled)
            {
                completed?.Invoke(false);
                return;
            }

            _clipCache.PreloadAsync(address, policy, completed);
        }

        /// <inheritdoc />
        public bool UnloadClipCache(string address, bool force = false)
            => !_unityAudioDisabled && _clipCache.Unload(address, force);

        /// <inheritdoc />
        public void ClearClipCache(bool force = false)
        {
            if (_unityAudioDisabled) return;
            _clipCache.ClearCache(force);
        }

        #endregion 资源池 [ASSET POOL]

        #region 事件 [EVENTS]

        /// <summary>
        /// 释放除了持久性的音频之外的所有音频（仅 Single 整景切换；Additive 永不自动停音）。
        /// </summary>
        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode loadSceneMode)
        {
            if (!AudioBackendPolicy.ShouldStopNonPersistentOnSceneLoad(loadSceneMode)) return;
            StopAllButPersistent(fadeoutDuration: AudioAgent.FADEOUT_DEFAULT_DURATION);
        }

        #endregion 事件 [EVENTS]
    }
}
