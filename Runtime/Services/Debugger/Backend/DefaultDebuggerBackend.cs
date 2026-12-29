using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using UnityEngine;
using UObject = UnityEngine.Object;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Debugger
{
    /// <summary>
    /// 基于 UI Toolkit 运行时界面的默认调试器处理器。
    /// </summary>
    /// <remarks>
    /// 调试器服务后端（<see cref="IDebuggerService"/> 契约实现，由容器注册驱动）：持有窗口注册表与日志捕获器，按激活策略解析悬浮入口可见性， <br />
    /// 并在首个 Tick 懒建运行时宿主 <see cref="DebuggerRuntimeHost"/>（无资产依赖）。
    /// </remarks>
    [Serializable]
    [ProviderDisplay(title: "内置调试器", description: "UI Toolkit 运行时调试台（FPS/Console/窗口注册），无资产依赖")]
    [MovedFrom(true, "Moirai.Atropos.Debugger", "Moirai.Atropos", "DefaultDebuggerHandler")]
    internal sealed class DefaultDebuggerBackend : ServiceBase, IServiceTickable, IDebuggerService
    {
        #region 字段 [FIELDS]

        [SerializeField] private int m_ConsoleCapacity = 256;

        [SerializeField] private float m_FpsUpdateInterval = 0.5f;

        [SerializeField] private bool m_StatsOverlayVisible = false;

        [SerializeField, Range(0.2f, 1f)] private float m_WindowOpacity = 1f;

        [NonSerialized] private readonly List<IDebuggerWindow> _windowBuffer = new List<IDebuggerWindow>(32);
        [NonSerialized] private DebuggerWindowRegistry _windowRegistry;
        [NonSerialized] private DebuggerLogCapture _logCapture;
        [NonSerialized] private DebuggerRuntimeHost _host;
        [NonSerialized] private bool _activeWindow;
        [NonSerialized] private bool _showFullWindow;
        [NonSerialized] private bool _hostPending;
        [NonSerialized] private bool _builtInWindowsRegistered;
        [NonSerialized] private readonly List<IService> _panelScanBuffer = new List<IService>(16);
        [NonSerialized] private readonly List<IService> _panelRegisteredServices = new List<IService>(16);
        [NonSerialized] private IServiceRegistryAccess _registryAccess;
        [NonSerialized] private IServiceInterceptor _panelInterceptor;

        #endregion

        #region 属性 [PROPERTIES]

        /// <summary>获取控制台环形缓冲容量。</summary>
        public int ConsoleCapacity => m_ConsoleCapacity;

        /// <summary>获取悬浮入口与统计的帧率刷新间隔（秒）。</summary>
        public float FpsUpdateInterval => m_FpsUpdateInterval;

        /// <summary>获取常驻统计 HUD 初始可见性。</summary>
        public bool StatsOverlayVisible => m_StatsOverlayVisible;

        /// <summary>获取主窗口不透明度（0.2-1）。</summary>
        public float WindowOpacity => m_WindowOpacity;

        /// <inheritdoc />
        public bool ActiveWindow
        {
            get
            {
                return _activeWindow;
            }
            set
            {
                _activeWindow = value;
                if (_activeWindow)
                {
                    // 运行期从关闭切到开启时补齐内置窗口与日志捕获（OnInit 未激活路径下两者都没起）
                    EnsureBuiltInWindowsRegistered();
                    if (_logCapture != null && !_logCapture.IsRunning)
                    {
                        _logCapture.Start();
                    }

                    _hostPending = true;
                }
                else
                {
                    _showFullWindow = false;
                    if (_host != null)
                    {
                        _host.ShowFullWindow = false;
                    }
                }

                if (_host != null)
                {
                    _host.SetRootVisible(_activeWindow);
                }
            }
        }

        /// <inheritdoc />
        public bool ShowFullWindow
        {
            get
            {
                // 宿主存在时以其为唯一事实源：悬浮入口点击、标题栏关闭等 UI 路径只改宿主状态，
                // 读旧缓存会与实际窗口脱节——Tick 门控随之失效（控制台停止接收新日志）。
                return _host != null ? _host.ShowFullWindow : _showFullWindow;
            }
            set
            {
                _showFullWindow = value;
                if (_host != null)
                {
                    _host.ShowFullWindow = value;
                }
            }
        }

        /// <inheritdoc />
        public DebuggerWindowRegistry WindowRegistry => _windowRegistry;

        /// <inheritdoc />
        public DebuggerLogCapture LogCapture => _logCapture;

        /// <summary>激活策略覆盖点（测试 / 代码装配用；<c>null</c> 表示用 <see cref="DebuggerServiceSettings"/> 的配置）。</summary>
        internal DebuggerActiveWindowType? Internal_ActiveWindowTypeOverride { get; set; }

        #endregion

        #region 生命周期 [LIFECYCLE]

        /// <inheritdoc />
        public override int Priority => ServicePriorityOrder.DEBUGGER;

        /// <inheritdoc />
        protected override void OnInit()
        {
            _windowRegistry = new DebuggerWindowRegistry();
            _logCapture = new DebuggerLogCapture(m_ConsoleCapacity > 0 ? m_ConsoleCapacity : DEFAULT_CONSOLE_CAPACITY);
            _showFullWindow = false;
            _hostPending = false;
            _builtInWindowsRegistered = false;

            _activeWindow = ResolveActivation(Internal_ActiveWindowTypeOverride ?? DebuggerServiceSettings.ActiveWindowType);
            if (_activeWindow)
            {
                // 内置窗口随激活门控：从不打开的构建里不该付全部窗体的构造与 Initialize
                EnsureBuiltInWindowsRegistered();
                // 日志捕获随激活门控——AlwaysClose（生产）下不订阅日志回调、不驻留环形缓冲
                _logCapture.Start();
                _hostPending = true;
            }

            _panelRegisteredServices.Clear();
            _panelScanBuffer.Clear();
            _registryAccess = Context as IServiceRegistryAccess;
            if (_registryAccess != null)
            {
                if (_panelInterceptor != null)
                {
                    _registryAccess.RemoveInterceptor(_panelInterceptor);
                }
                _panelInterceptor = new ServicePanelInterceptor(this);
                _registryAccess.AddInterceptor(_panelInterceptor);
                DiscoverRegisteredServicePanels();
            }
        }

        /// <inheritdoc />
        protected override void OnShutdown()
        {
            // 缓存失效钩子先于后端收口：由生成槽位清空承接
            // 槽位失效只在真实容器拆除时发生（State 门）：handler 内部复用 OnShutdown 做引导重置时不清槽
            if (State >= EServiceState.ShuttingDown)
            {
                DebuggerService.InvalidateHandler(this);
            }

            if (_registryAccess != null && _panelInterceptor != null)
            {
                _registryAccess.RemoveInterceptor(_panelInterceptor);
            }
            _panelInterceptor = null;
            _registryAccess = null;
            _panelRegisteredServices.Clear();
            _panelScanBuffer.Clear();

            _activeWindow = false;
            _showFullWindow = false;
            _hostPending = false;

            if (_host != null)
            {
                _host.Shutdown();
                UObject.Destroy(_host.gameObject);
                _host = null;
            }

            // 未初始化销毁路径（世界 Dispose 未激活桶）_windowRegistry/_logCapture 可为 null
            _windowBuffer.Clear();
            _windowRegistry?.CollectWindows(_windowBuffer);
            for (int i = 0; i < _windowBuffer.Count; i++)
            {
                _windowBuffer[i].Shutdown();
            }

            _windowBuffer.Clear();
            _logCapture?.Stop();
            _windowRegistry = null;
            _logCapture = null;
        }

        /// <inheritdoc />
        public void Tick(float elapseSeconds, float realElapseSeconds)
        {
            // 未就绪静默降级（OnInit 失败的服务不得毒化整帧）
            if (_logCapture == null) return;

            _logCapture.Drain();

            if (_hostPending && _activeWindow)
            {
                _hostPending = false;
                CreateHost();
            }

            // 完整窗口展开（以宿主实际状态为准——UI 开合路径不经过处理器字段）时才轮询可见窗口
            if (!_activeWindow || _host == null || !_host.ShowFullWindow)
            {
                return;
            }

            // 未初始化/已关停路径注册表可能为空（与 UnregisterDebuggerWindow 的判空一致）
            IDebuggerWindow selectedWindow = _windowRegistry?.SelectedWindow;
            selectedWindow?.OnUpdate(elapseSeconds, realElapseSeconds);
        }

        #endregion

        #region 窗口管理 [WINDOW MANAGEMENT]

        /// <inheritdoc />
        public void RegisterDebuggerWindow(string path, IDebuggerWindow window, params object[] args)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new GameException("Path is invalid.");
            }

            if (window == null)
            {
                throw new GameException("Debugger window is invalid.");
            }

            if (_windowRegistry == null)
            {
                throw new GameException("Debugger window registry is not initialized.");
            }

            _windowRegistry.Register(path, window);
            window.Initialize(args);
        }

        /// <inheritdoc />
        public bool UnregisterDebuggerWindow(string path)
        {
            // 未初始化时注册表不存在，语义等价「窗口从未注册」
            if (_windowRegistry == null)
            {
                return false;
            }

            IDebuggerWindow window = _windowRegistry.GetWindow(path);
            if (window == null)
            {
                return false;
            }

            bool wasSelected = ReferenceEquals(_windowRegistry.SelectedWindow, window);
            if (!_windowRegistry.Unregister(path))
            {
                return false;
            }

            if (wasSelected)
            {
                _showFullWindow = false;
                if (_host != null)
                {
                    _host.ShowFullWindow = false;
                }
            }

            window.Shutdown();
            if (_host != null)
            {
                _host.RemoveCachedView(window);
            }

            return true;
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IDebuggerWindow GetDebuggerWindow(string path)
        {
            // 未初始化/已关停路径注册表可能为空：语义等价「窗口未注册」
            return _windowRegistry?.GetWindow(path);
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool SelectDebuggerWindow(string path)
        {
            return _windowRegistry != null && _windowRegistry.SelectWindow(path);
        }

        #endregion

        #region 私有 [PRIVATE]

        private const int DEFAULT_CONSOLE_CAPACITY = 256;

        private void DiscoverRegisteredServicePanels()
        {
            if (_registryAccess == null) return;

            DiscoverScope(EServiceScopeKind.App);
            DiscoverScope(EServiceScopeKind.Scene);
            DiscoverScope(EServiceScopeKind.Gameplay);
            _panelScanBuffer.Clear();
        }

        private void DiscoverScope(EServiceScopeKind scope)
        {
            _panelScanBuffer.Clear();
            _registryAccess.SnapshotRegisteredServices(scope, _panelScanBuffer);
            for (int i = 0; i < _panelScanBuffer.Count; i++)
            {
                TryRegisterServicePanels(_panelScanBuffer[i]);
            }
        }

        private void TryRegisterServicePanels(IService service)
        {
            if (service is not IServiceDebuggerPanels panels || _windowRegistry == null) return;

            for (int i = 0; i < _panelRegisteredServices.Count; i++)
            {
                if (ReferenceEquals(_panelRegisteredServices[i], service)) return;
            }

            try
            {
                panels.RegisterDebuggerPanels(this);
                _panelRegisteredServices.Add(service);
            }
            catch (Exception ex)
            {
                LogUtility.Error("Debugger panel registration failed for service '{0}':\n{1}",
                    service.GetType().FullName, ex);
            }
        }

        private void TryUnregisterServicePanels(IService service)
        {
            int index = -1;
            for (int i = 0; i < _panelRegisteredServices.Count; i++)
            {
                if (ReferenceEquals(_panelRegisteredServices[i], service))
                {
                    index = i;
                    break;
                }
            }

            if (index < 0) return;
            _panelRegisteredServices.RemoveAt(index);

            if (service is IServiceDebuggerPanels panels)
            {
                try
                {
                    panels.UnregisterDebuggerPanels(this);
                }
                catch (Exception ex)
                {
                    LogUtility.Error("Debugger panel unregistration failed for service '{0}':\n{1}",
                        service.GetType().FullName, ex);
                }
            }
        }

        private sealed class ServicePanelInterceptor : IServiceInterceptor
        {
            private readonly DefaultDebuggerBackend _owner;

            public ServicePanelInterceptor(DefaultDebuggerBackend owner)
            {
                _owner = owner;
            }

            public void OnServiceRegistered(IService service, Type contractType, EServiceScopeKind scope)
            {
                _owner.TryRegisterServicePanels(service);
            }

            public void OnServiceShutdown(IService service)
            {
                _owner.TryUnregisterServicePanels(service);
            }

            public void OnServiceUnregistered(IService service)
            {
                _owner.TryUnregisterServicePanels(service);
            }
        }

        private void CreateHost()
        {
            if (_host != null)
            {
                return;
            }

            GameObject hostObject = new GameObject("[Debugger Runtime Host]");
            UObject.DontDestroyOnLoad(hostObject);
            _host = hostObject.AddComponent<DebuggerRuntimeHost>();
            _host.Initialize(this);
            _host.ShowFullWindow = _showFullWindow;
        }

        private static bool ResolveActivation(DebuggerActiveWindowType activeWindowType)
        {
            switch (activeWindowType)
            {
                case DebuggerActiveWindowType.AlwaysOpen:
                    return true;

                case DebuggerActiveWindowType.OnlyOpenWhenDevelopment:
                    return Debug.isDebugBuild || CommandLineUtility.GetShowDebugger();

                case DebuggerActiveWindowType.OnlyOpenInEditor:
                    return Application.isEditor || CommandLineUtility.GetShowDebugger();

                default:
                    return CommandLineUtility.GetShowDebugger();
            }
        }

        /// <summary>
        /// 补齐内置调试窗口：只在调试器真正激活时执行一次。
        /// </summary>
        /// <remarks>
        /// 未激活的构建（<see cref="DebuggerActiveWindowType.OnlyOpenWhenDevelopment"/> 且非 debug， <br />
        /// 或 <see cref="DebuggerActiveWindowType.AlwaysClose"/>）注册表保持为空。
        /// </remarks>
        private void EnsureBuiltInWindowsRegistered()
        {
            if (_builtInWindowsRegistered)
            {
                return;
            }

            _builtInWindowsRegistered = true;
            RegisterBuiltInWindows();
        }

        private void RegisterBuiltInWindows()
        {
            RegisterDebuggerWindow("Console", new ConsoleWindow(), _logCapture);
            RegisterDebuggerWindow("Information/System", new SystemInformationWindow());
            RegisterDebuggerWindow("Information/Environment", new EnvironmentInformationWindow());
            RegisterDebuggerWindow("Information/Screen", new ScreenInformationWindow());
            RegisterDebuggerWindow("Information/Graphics", new GraphicsInformationWindow());
            RegisterDebuggerWindow("Information/Input", new InputInformationWindow());
            RegisterDebuggerWindow("Information/Other/Scene", new SceneInformationWindow());
            RegisterDebuggerWindow("Information/Other/Time", new TimeInformationWindow());
            RegisterDebuggerWindow("Information/Other/Quality", new QualityInformationWindow());
            RegisterDebuggerWindow("Information/Other/Path", new PathInformationWindow());
            RegisterDebuggerWindow("Profiler/Summary", new ProfilerInformationWindow());
            RegisterDebuggerWindow("Profiler/Memory/Summary", new RuntimeMemorySummaryWindow());
            RegisterDebuggerWindow("Profiler/Memory/All", new RuntimeMemoryInformationWindow<UObject>());
            RegisterDebuggerWindow("Profiler/Memory/Texture", new RuntimeMemoryInformationWindow<Texture>());
            RegisterDebuggerWindow("Profiler/Memory/Mesh", new RuntimeMemoryInformationWindow<Mesh>());
            RegisterDebuggerWindow("Profiler/Memory/Material", new RuntimeMemoryInformationWindow<Material>());
            RegisterDebuggerWindow("Profiler/Memory/Shader", new RuntimeMemoryInformationWindow<Shader>());
            RegisterDebuggerWindow("Profiler/Memory/AnimationClip", new RuntimeMemoryInformationWindow<AnimationClip>());
            RegisterDebuggerWindow("Profiler/Memory/AudioClip", new RuntimeMemoryInformationWindow<AudioClip>());
            RegisterDebuggerWindow("Profiler/Memory/Font", new RuntimeMemoryInformationWindow<Font>());
            RegisterDebuggerWindow("Profiler/Memory/TextAsset", new RuntimeMemoryInformationWindow<TextAsset>());
            RegisterDebuggerWindow("Profiler/Memory/ScriptableObject", new RuntimeMemoryInformationWindow<ScriptableObject>());
            RegisterDebuggerWindow("Profiler/Memory Pool", new MemoryPoolInformationWindow());
            RegisterDebuggerWindow("Profiler/Service Kernel", new ServiceKernelDebuggerWindow());
            RegisterDebuggerWindow("Other/Settings", new SettingsWindow());
            RegisterDebuggerWindow("Other/Game Settings", new GameAppInformationWindow());
            RegisterDebuggerWindow("Other/Operations", new OperationsWindow());
        }

        #endregion
    }
}
