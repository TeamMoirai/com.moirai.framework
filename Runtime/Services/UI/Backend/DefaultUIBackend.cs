using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Moirai.Atropos.ConfigTable;
using Moirai.Atropos.Debugger;
using Moirai.Atropos.Input;
using Moirai.Atropos.Localization;
using Moirai.Atropos.Scene;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Dialogs;
using Moirai.Atropos.UI.Loading;
using Moirai.Atropos.UI.Toast;
using Moirai.Atropos.UI.UGUI;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// UI 服务组合根：实例化服务，持有共享窗口栈、导航、协调器与后端生命周期。
    /// </summary>
    /// <remarks>
    /// UI 服务默认后端（命名空间 <c>Moirai.Atropos.UI.Runtime</c>），静态入口见 <c>Moirai.Atropos.UI.UIService</c>。<br />
    /// 组合根只做装配：开窗/关窗主干在 <see cref="UIOpenCoordinator"/>/<see cref="UICloseCoordinator"/>，栈与模态在 <see cref="UIWindowLedger"/>。
    /// </remarks>
    [MovedFrom(true, "Moirai.Atropos.UI.Runtime", "Moirai.Atropos", "DefaultUIHandler")]
    public sealed class DefaultUIBackend : ServiceBase, IUIService, IServiceTickable, IAsyncShutdownService, IServiceDebuggerPanels
    {
        /// <summary>共享窗口栈。</summary>
        private readonly UIWindowLedger _ledger = new UIWindowLedger();

        /// <summary>统一焦点协调器。</summary>
        private readonly UIFocusCoordinator _focusCoordinator = new UIFocusCoordinator();

        /// <summary>UI 诊断。</summary>
        private readonly UIDiagnostics _diagnostics = new UIDiagnostics();

        /// <summary>构建器注入的后端工厂。</summary>
        private readonly List<IUIBackendFactory> _backendFactories;

        /// <summary>已初始化的后端实例。</summary>
        private readonly List<IUIBackend> _backends = new List<IUIBackend>();

        /// <summary>所有 UI 对象统一使用的层。</summary>
        private readonly int _uiLayer;

        /// <summary>栈内是否存在模态窗；用于向后端转发交互压制（变化时才调）。</summary>
        private bool _isInteractionBlocked;

        /// <summary>开窗协调器。</summary>
        private readonly UIOpenCoordinator _openCoordinator;

        /// <summary>关窗协调器。</summary>
        private readonly UICloseCoordinator _closeCoordinator;

        /// <summary>转场超时调度（Tick 驱动）。</summary>
        private readonly UITransitionTimeoutScheduler _transitionTimeout = new UITransitionTimeoutScheduler();

        /// <summary>装载超时调度（Tick 驱动）。</summary>
        private readonly UITransitionTimeoutScheduler _loadTimeout = new UITransitionTimeoutScheduler();

        /// <summary>安全区适配（Tick 驱动，宿主按能力探测）。</summary>
        private readonly UISafeAreaController _safeAreaController;

        /// <summary>停放到期窗口缓冲（跨帧复用，稳态零分配）。</summary>
        private readonly List<UIWindow> _expiredParkedBuffer = new List<UIWindow>(8);

        /// <summary>应用暂停位（运行期由 GameApp 派发；Toast/Loading 计时冻结消费）。</summary>
        private bool _isApplicationPaused;

        /// <summary>应用暂停订阅（成对注销）。</summary>
        private GameApp.Subscription _pauseSubscription;

        /// <summary>转场超时秒数覆盖；NaN 表示读设置资产。</summary>
        private readonly float _transitionTimeoutSecondsOverride;

        /// <summary>装载超时秒数覆盖；NaN 表示读设置资产。</summary>
        private readonly float _loadTimeoutSecondsOverride;

        /// <summary>页面导航服务。</summary>
        private readonly UINavigationService _navigation;

        /// <summary>对话框服务（展示器经构建器注入）。</summary>
        private readonly UIDialogService _dialogs;

        /// <summary>Toast 服务（展示器经构建器注入）。</summary>
        private readonly UIToastService _toast;

        /// <summary>Loading 服务（展示器经构建器注入）。</summary>
        private readonly UILoadingService _loading;

        /// <summary>绑定作用域工厂。</summary>
        private readonly Func<IBindingScope> _bindingScopeFactory;

        /// <summary>集合绑定增量落地器（生产绑定作用域的构造参数）。</summary>
        private readonly ICollectionBindDispatcher _collectionDispatcher;

        /// <summary>默认后端标识；空表示取初始化顺序首个后端。</summary>
        private readonly string _defaultBackendId;

        /// <summary>服务关停取消源（关停时 Dispose，复活时重建）。</summary>
        private CancellationTokenSource _shutdownCancellation = new CancellationTokenSource();

        /// <summary>异步关闭阶段已启动（与同步关停门分离，避免异步阶段置位后同步兑底被跳过）。</summary>
        private bool _asyncShutdownStarted;

        /// <summary>服务是否已关停。</summary>
        private bool _isShutdown;

        /// <summary>生命周期代际：每次 OnInit 递增，异步续体据此识别自己是否属于被关闭的旧会话。</summary>
        private int _lifecycleGeneration;

        /// <summary>统一输入协调器。</summary>
        private readonly UIInputCoordinator _inputCoordinator;

        /// <summary>输入服务契约（OnInit 经当前上下文软解析；未注册时调用降级为空操作）。</summary>
        private IInputService _input;

        /// <summary>配置表服务契约（窗口资产地址经其窗口地址能力解析）。</summary>
        private IConfigTableService _configTable;

        /// <summary>「配置表后端不提供窗口地址能力」一次性诊断闸门（不序列化；随 OnInit 复位）。</summary>
        private bool _hasWarnedNoWindowCapability;

        /// <summary>本地化服务契约（窗口文本经实例）。</summary>
        private ILocalizationService _localization;

        /// <summary>场景服务契约（主场景切换经本世界实例事件订阅；未注册时为空）。</summary>
        private ISceneService _scene;

        /// <summary>调试窗口登记路径。</summary>
        private const string DebugWindowPath = "Profiler/UI";

        /// <summary>
        /// 构造 UI 服务（支持 App 作用域注册与隔离测试实例两种用法）。
        /// </summary>
        /// <param name="backendFactories">后端工厂集合；空集合时回退到 <see cref="UIBackendCatalog"/> 公开登记目录。</param>
        /// <param name="bindingScopeFactory">绑定作用域工厂；空值使用生产 BindingContext。</param>
        /// <param name="defaultBackendId">默认后端标识；空值取初始化优先级最高者。</param>
        /// <param name="collectionDispatcher">集合绑定增量落地器；空值时集合绑定走水位回退。</param>
        /// <param name="uiLayer">所有 UI 对象统一使用的层；默认 UI(5)。</param>
        /// <param name="transitionTimeoutSeconds">转场超时秒数覆盖；NaN 表示读设置资产。</param>
        /// <param name="loadTimeoutSeconds">装载超时秒数覆盖；NaN 表示读设置资产。</param>
        /// <param name="dialogPresenter">对话框展示器。</param>
        /// <param name="toastPresenter">Toast 展示器。</param>
        /// <param name="toastMaxOnScreen">Toast 同屏上限。</param>
        /// <param name="toastDefaultDuration">Toast 默认时长。</param>
        /// <param name="loadingPresenter">Loading 展示器。</param>
        /// <param name="loadingMinDisplaySeconds">Loading 最短展示时长。</param>
        public DefaultUIBackend(IEnumerable<IUIBackendFactory> backendFactories,
            Func<IBindingScope> bindingScopeFactory = null, string defaultBackendId = null,
            ICollectionBindDispatcher collectionDispatcher = null, int uiLayer = 5,
            float transitionTimeoutSeconds = float.NaN, IUIDialogPresenter dialogPresenter = null,
            IUIToastPresenter toastPresenter = null, int toastMaxOnScreen = 4, float toastDefaultDuration = 3f,
            IUILoadingPresenter loadingPresenter = null, float loadingMinDisplaySeconds = 0f,
            float loadTimeoutSeconds = float.NaN)
        {
            _uiLayer = uiLayer < 0 ? 0 : uiLayer > 31 ? 31 : uiLayer;
            _transitionTimeoutSecondsOverride = transitionTimeoutSeconds;
            _loadTimeoutSecondsOverride = loadTimeoutSeconds;
            _backendFactories = backendFactories != null
                ? new List<IUIBackendFactory>(backendFactories)
                : new List<IUIBackendFactory>();
            if (_backendFactories.Count == 0)
            {
                var registrations = new List<UIBackendCatalog.UIBackendRegistration>(4);
                UIBackendCatalog.ExportOrderedRegistrations(registrations);
                for (var i = 0; i < registrations.Count; i++)
                {
                    _backendFactories.Add(registrations[i].Factory);
                }
            }

            _defaultBackendId = defaultBackendId;
            _bindingScopeFactory = bindingScopeFactory ?? CreateBindingScope;
            _collectionDispatcher = collectionDispatcher;
            _safeAreaController = new UISafeAreaController(_backends);
            _dialogs = new UIDialogService(dialogPresenter);
            _toast = new UIToastService(toastPresenter, toastMaxOnScreen, toastDefaultDuration);
            _loading = new UILoadingService(loadingPresenter, loadingMinDisplaySeconds);
            _openCoordinator = new UIOpenCoordinator(_ledger, _diagnostics, ResolveBackend,
                _bindingScopeFactory, ResolveAssetLocation, _transitionTimeout, this, _loadTimeout);
            _closeCoordinator = new UICloseCoordinator(_ledger, _diagnostics, ClearFocusFor,
                _transitionTimeout);
            _navigation = new UINavigationService(new ServiceNavigationOpener(this), null, _diagnostics);
            _inputCoordinator = new UIInputCoordinator(_focusCoordinator, GetTopWindowForInput);
        }

        /// <summary>生产绑定作用域（方法组替代 lambda，避免构造期生成展示类）。</summary>
        private IBindingScope CreateBindingScope() => new BindingContext
        {
            Localization = new MoiraiLocalizationProvider(this),
            CollectionDispatcher = _collectionDispatcher
        };

        /// <summary>输入仲裁取栈顶窗口（方法组，供 <see cref="UIInputCoordinator"/> 每帧轮询）。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private UIWindow GetTopWindowForInput() => _ledger.GetTopWindow();

        #region 公开访问 [ACCESSORS]

        /// <summary>获取共享窗口栈（供输入仲裁与调试器接线）。</summary>
        public UIWindowLedger Ledger => _ledger;

        /// <summary>获取统一焦点协调器（供后端控件桥上报焦点）。</summary>
        public UIFocusCoordinator FocusCoordinator => _focusCoordinator;

        /// <summary>获取统一输入协调器（供输入服务投递事件）。</summary>
        public UIInputCoordinator InputCoordinator => _inputCoordinator;

        /// <summary>获取页面导航服务。</summary>
        public UINavigationService Navigation => _navigation;

        /// <inheritdoc />
        public IUIDialogService Dialogs => _dialogs;

        /// <inheritdoc />
        public IUIToastService Toast => _toast;

        /// <inheritdoc />
        public IUILoadingService Loading => _loading;

        /// <summary>获取 UI 诊断快照（供调试窗口读取）。</summary>
        public UIDiagnostics Diagnostics => _diagnostics;

        /// <summary>获取窗口账本（供调试窗口只读快照）。</summary>
        public UIWindowLedger DebugLedger => _ledger;

        /// <inheritdoc />
        public UISnapshot CaptureSnapshot()
        {
            var windows = _ledger.GetAllWindows();
            var rows = new UIWindowSnapshot[windows.Count];
            for (var i = 0; i < windows.Count; i++)
            {
                var window = windows[i];
                var isParked = _ledger.TryGetParkedCache(window.WindowId, out var ttl, out var age);
                var remaining = 0f;
                if (isParked)
                {
                    remaining = ttl < 0f ? -1f : Mathf.Max(0f, ttl - age);
                }

                rows[i] = new UIWindowSnapshot(window.WindowId, window.Handle.Id, window.Runtime.Generation,
                    window.Runtime.State, window.Runtime.Visible, window.Runtime.Interactable, window.Runtime.Depth,
                    window.WindowLayer, window.IsModal, window.IsPersistent, isParked, remaining,
                    _navigation.Contains(window.Handle), window.BindingScope != null, window.AssetLocation,
                    window.FromResources);
            }

            var page = _navigation.CurrentPage;
            return new UISnapshot(rows, _navigation.Depth, page?.WindowId, _ledger.CurrentModal?.WindowId,
                _ledger.GetTopWindow()?.WindowId, _focusCoordinator.CurrentFocus?.OwnerHandle.Id ?? 0,
                _loading?.ActiveCount ?? 0, _loading?.IsShowing ?? false, _toast?.ActiveCount ?? 0,
                new UIDiagnosticsSnapshot(_diagnostics.OpenWindowCount, _diagnostics.CloseWindowCount,
                    _diagnostics.OpenFailureCount, _diagnostics.HookFailureCount,
                    _diagnostics.TransitionTimeoutCount, _diagnostics.LastErrorCode,
                    _diagnostics.LastErrorWindowId),
                _diagnostics.CaptureRecentEvents());
        }

        /// <summary>获取当前最上层模态窗口；无模态为 <c>null</c>。</summary>
        public UIWindow CurrentModal => _ledger.CurrentModal;

        /// <summary>获取当前是否处于应用暂停（内部诊断与计时冻结消费）。</summary>
        internal bool IsApplicationPaused => _isApplicationPaused;

        /// <summary>获取安全区适配器（测试注入假屏幕快照）。</summary>
        internal UISafeAreaController SafeAreaController => _safeAreaController;

        /// <summary>获取首个 UGUI 后端宿主的 UI 相机；无 UGUI 后端或宿主未初始化为 <c>null</c>。</summary>
        /// <remarks>供业务胶水层做射线/悬停判定使用（门面 <c>GameApp.UI.UICamera</c> 同值转发）。</remarks>
        public Camera UICamera
        {
            get
            {
                for (var i = 0; i < _backends.Count; i++)
                {
                    if (_backends[i] is IUIViewCamera cameraBackend)
                    {
                        return cameraBackend.Camera;
                    }
                }

                return null;
            }
        }

        #endregion 公开访问 [ACCESSORS]

        #region IUIService [SERVICE CONTRACT]

        /// <inheritdoc />
        public UniTask<UIOpenResult> OpenAsync<TWindow, TArgs>(string windowId, TArgs args,
            UIOpenOptions options = default, CancellationToken ct = default) where TWindow : UIWindow, new()
        {
            UIOperationScheduler.AssertMainThread("GameApp.UI.OpenAsync");
            if (_isShutdown)
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.BackendUnavailable, null));
            }

            int generation = _lifecycleGeneration;
            var linked = CreateLinkedCancellation(ct);
            GameProfiler.BeginSample("UI.Open");
            UniTask<UIOpenResult> pending;
            try
            {
                pending = _openCoordinator.OpenAsync<TWindow, TArgs>(windowId, args, options.BackendId,
                    ResolveLinkedToken(linked, _shutdownCancellation.Token));
            }
            catch (Exception ex)
            {
                GameProfiler.EndSample();
                linked?.Dispose();
                // 保持原 async 契约：同步异常以 faulted UniTask 返回，不改变调用方观测语义。
                return UniTask.FromException<UIOpenResult>(ex);
            }

            // 同步完成快路径：复用/已开窗/参数失败均不进入 async 状态机（Debug/Release 稳定 0 分配）。
            if (pending.Status == UniTaskStatus.Succeeded)
            {
                GameProfiler.EndSample();
                linked?.Dispose();
                var result = pending.GetAwaiter().GetResult();
                return FinalizeOpen(generation, result);
            }

            return AwaitOpenAsync(pending, generation, linked);
        }

        /// <inheritdoc />
        public UniTask<UIOpenResult> OpenAsync<TArgs>(UIOpenRequest<TArgs> request,
            CancellationToken ct = default) where TArgs : IUIParameterSet
        {
            UIOperationScheduler.AssertMainThread("GameApp.UI.OpenAsync");
            if (_isShutdown)
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.BackendUnavailable, null));
            }

            int generation = _lifecycleGeneration;
            var linked = CreateLinkedCancellation(ct);
            GameProfiler.BeginSample("UI.Open");
            UniTask<UIOpenResult> pending;
            try
            {
                pending = _openCoordinator.OpenDynamicAsync(request,
                    ResolveLinkedToken(linked, _shutdownCancellation.Token));
            }
            catch (Exception ex)
            {
                GameProfiler.EndSample();
                linked?.Dispose();
                // 保持原 async 契约：同步异常以 faulted UniTask 返回，不改变调用方观测语义。
                return UniTask.FromException<UIOpenResult>(ex);
            }

            if (pending.Status == UniTaskStatus.Succeeded)
            {
                GameProfiler.EndSample();
                linked?.Dispose();
                return FinalizeOpen(generation, pending.GetAwaiter().GetResult());
            }

            return AwaitOpenAsync(pending, generation, linked);
        }

        /// <summary>开窗同步结算：关停/世界重建代次失配按 Cancelled，否则同步焦点并回传结果。</summary>
        private UniTask<UIOpenResult> FinalizeOpen(int generation, UIOpenResult result)
        {
            if (generation != _lifecycleGeneration || _isShutdown)
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.Cancelled, null));
            }

            SynchronizeFocus(result);
            return UniTask.FromResult(result);
        }

        /// <summary>开窗异步续体：仅真正跨帧的装载路径进入，承接采样收尾、代次校验与焦点同步。</summary>
        private async UniTask<UIOpenResult> AwaitOpenAsync(UniTask<UIOpenResult> pending, int generation,
            CancellationTokenSource linked)
        {
            UIOpenResult result;
            try
            {
                result = await pending;
            }
            finally
            {
                GameProfiler.EndSample();
                linked?.Dispose();
            }

            if (generation != _lifecycleGeneration || _isShutdown)
            {
                return new UIOpenResult(EUIErrorCode.Cancelled, null);
            }

            SynchronizeFocus(result);
            return result;
        }

        /// <inheritdoc />
        public UniTask CloseAsync(UIWindowHandle handle, UICloseOptions options = default,
            CancellationToken ct = default)
        {
            UIOperationScheduler.AssertMainThread("GameApp.UI.CloseAsync");
            if (_isShutdown)
            {
                return UniTask.CompletedTask;
            }

            GameProfiler.BeginSample("UI.Close");
            UniTask pending;
            try
            {
                pending = _closeCoordinator.CloseAsync(handle, options, ct);
            }
            catch (Exception ex)
            {
                GameProfiler.EndSample();
                return UniTask.FromException(ex);
            }

            if (pending.Status == UniTaskStatus.Succeeded)
            {
                GameProfiler.EndSample();
                ClearFocusFor(handle);
                return UniTask.CompletedTask;
            }

            return AwaitCloseAsync(pending, handle);
        }

        /// <summary>关窗异步续体：仅带过渡或装载中关闭路径进入。</summary>
        private async UniTask AwaitCloseAsync(UniTask pending, UIWindowHandle handle)
        {
            try
            {
                await pending;
            }
            finally
            {
                GameProfiler.EndSample();
            }

            ClearFocusFor(handle);
        }

        /// <inheritdoc />
        public UIWindow GetWindow(string windowId)
        {
            UIOperationScheduler.AssertMainThread("GameApp.UI.GetWindow");
            return _ledger.TryGet(windowId, out var window) ? window : null;
        }

        /// <inheritdoc />
        public bool HasWindow(string windowId)
        {
            UIOperationScheduler.AssertMainThread("GameApp.UI.HasWindow");
            return _ledger.TryGet(windowId, out _);
        }

        /// <inheritdoc />
        public UIWindow GetTopWindow()
        {
            UIOperationScheduler.AssertMainThread("GameApp.UI.GetTopWindow");
            return _ledger.GetTopWindow();
        }

        /// <inheritdoc />
        public bool HandleSystemBack()
        {
            UIOperationScheduler.AssertMainThread("GameApp.UI.HandleSystemBack");
            if (_dialogs != null && _dialogs.ConsumeBack())
            {
                return true;
            }

            var modal = _ledger.CurrentModal;
            if (modal != null && !_navigation.Contains(modal.Handle))
            {
                _ = CloseAsync(modal.Handle, default, CancellationToken.None);
                return true;
            }

            if (_navigation.Depth > 0)
            {
                var task = _navigation.BackAsync(CancellationToken.None);
                if (task.Status == UniTaskStatus.Pending)
                {
                    return true;
                }

                return task.GetAwaiter().GetResult().Status != EUINavigationStatus.NotFound;
            }

            return false;
        }

        #endregion IUIService [SERVICE CONTRACT]

        #region 生命周期 [LIFECYCLE]

        /// <inheritdoc />
        protected override void OnInit()
        {
            // 复活：关闭标记/异步阶段标记复位，已 Dispose 的令牌源重建；代际递增使旧会话续体失效
            _isShutdown = false;
            _asyncShutdownStarted = false;
            _hasWarnedNoWindowCapability = false;
            _lifecycleGeneration++;
            _shutdownCancellation?.Dispose();
            _shutdownCancellation = new CancellationTokenSource();

            // 服务间引用范式：兄弟服务经当前上下文按契约解析（软消费——未注册时调用降级为空操作，
            // 与门面 Peek 落空同语义，但只认本世界绑定，不再误路由到默认世界）
            _input = Context?.GetService<IInputService>();
            _configTable = Context?.GetService<IConfigTableService>();
            _localization = Context?.GetService<ILocalizationService>();
            _scene = Context?.GetService<ISceneService>();

            var error = EnsureBackendsInitialized();
            if (error != EUIErrorCode.None)
            {
                throw new UIException(error, "UISERVICE: 后端初始化失败。");
            }

            _transitionTimeout.TimeoutSeconds = float.IsNaN(_transitionTimeoutSecondsOverride)
                ? UIServiceSettings.Instance.TransitionTimeoutSeconds
                : _transitionTimeoutSecondsOverride;
            _loadTimeout.TimeoutSeconds = float.IsNaN(_loadTimeoutSecondsOverride)
                ? UIServiceSettings.Instance.LoadTimeoutSeconds
                : _loadTimeoutSecondsOverride;

            // 平台钩子：运行期订阅应用暂停（MonoBehaviour 派发，EditMode 不可用），场景切换与低内存直连事件；
            // 先退订再订阅保证复活路径不重复挂接。
            if (Application.isPlaying)
            {
                _pauseSubscription ??= GameApp.AddOnApplicationPauseListener(OnApplicationPause);
            }

            Support.UISceneEventBridge.AddMainSceneChanged(_scene, OnMainSceneChanged);
            Application.lowMemory -= OnLowMemory;
            Application.lowMemory += OnLowMemory;
        }

        /// <summary>
        /// 异步关闭：取消在途 UI 异步操作并给已取消续体一个主线程窗口收尾，再放行同步兑底。
        /// </summary>
        /// <remarks>
        /// 取消 <c>_shutdownCancellation</c> 后，在途转场/异步加载的续体可能在后续帧才回到主线程；一帧 Yield 让它们先完成资源释放与退订， <br />
        /// 随后的同步 <see cref="OnShutdown"/>（关窗、停后端）再接管。同步关停门 <c>_isShutdown</c> 不在此置位——异步阶段未完成时兑底必须照常执行。
        /// </remarks>
        public async UniTask OnShutdownAsync(CancellationToken cancellationToken)
        {
            if (_isShutdown || _asyncShutdownStarted)
            {
                return;
            }

            _asyncShutdownStarted = true;
            _shutdownCancellation.Cancel();

            // 已取消续体的收尾窗口：仅让一帧，不等待动画完成（那由同步兑底的既有路径处理）；
            // 预算令牌取消时该让出直接抛 OperationCanceledException（容器按预期路径收口）。
            await UniTask.Yield(cancellationToken);
        }

        /// <inheritdoc />
        protected override void OnShutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;
            // 先取消在途开窗/等待——等待者离开即取消共享装载并在同步续体里回滚。
            _shutdownCancellation.Cancel();
            // 对全部 Record（Loading/Ready/Opening/Opened/Closing/Parked）跳过过渡强制终止。
            _closeCoordinator.ShutdownAll();
            _focusCoordinator.ClearFocus();
            _navigation.Reset();
            if (_input != null)
            {
                _input.PreventInteractionUI = false;
            }

            // 对话框在途结果以 Shutdown 收尾；Toast 永久拒绝新展示；Loading 收起视觉。
            _dialogs?.Shutdown();
            _toast?.Shutdown();
            _loading?.Shutdown();

            // 平台钩子成对注销。
            Support.UISceneEventBridge.RemoveMainSceneChanged(_scene, OnMainSceneChanged);
            _scene = null;
            Application.lowMemory -= OnLowMemory;
            _pauseSubscription?.Dispose();
            _pauseSubscription = null;

            // 按 ShutdownPriority 升序关停（数值小的先关），同档保持稳定注册顺序。
            if (_backends.Count > 1)
            {
                for (var i = 1; i < _backends.Count; i++)
                {
                    var current = _backends[i];
                    var insertAt = i;
                    while (insertAt > 0
                        && _backends[insertAt - 1].Descriptor.ShutdownPriority > current.Descriptor.ShutdownPriority)
                    {
                        _backends[insertAt] = _backends[insertAt - 1];
                        insertAt--;
                    }

                    _backends[insertAt] = current;
                }
            }

            for (var i = 0; i < _backends.Count; i++)
            {
                _backends[i].Shutdown();
            }

            _backends.Clear();
            _isInteractionBlocked = false;
            _shutdownCancellation.Dispose();
        }

        #region 调试面板 [DEBUGGER PANELS]

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.RegisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.RegisterDebuggerWindow(DebugWindowPath, new UIServiceDebuggerWindow(this));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceDebuggerPanels.UnregisterDebuggerPanels(IDebuggerService debugger)
        {
            debugger?.UnregisterDebuggerWindow(DebugWindowPath);
        }

        #endregion

        /// <inheritdoc />
        public void Tick(float elapseSeconds, float realElapseSeconds)
        {
            UIOperationScheduler.AssertMainThread("GameApp.UI.Tick");
            GameProfiler.BeginSample("UI.Tick");
            try
            {
                // 时间基准唯一取 realElapseSeconds（GameTime.unscaledTime 增量）：转场超时、停放 TTL 与 Toast 时长。
                _transitionTimeout.Tick(realElapseSeconds);
                _loadTimeout.Tick(realElapseSeconds);
                _toast?.Tick(_isApplicationPaused ? 0f : realElapseSeconds);
                _loading?.Tick(_isApplicationPaused ? 0f : realElapseSeconds);
                _safeAreaController.Tick(realElapseSeconds);
                _ledger.AccumulateParkedAges(realElapseSeconds, _expiredParkedBuffer);
                for (var i = 0; i < _expiredParkedBuffer.Count; i++)
                {
                    _closeCoordinator.DestroyParked(_expiredParkedBuffer[i]);
                }

                _expiredParkedBuffer.Clear();
            }
            finally
            {
                GameProfiler.EndSample();
            }
        }

        /// <summary>
        /// 应用暂停/恢复（GameApp 派发，运行期成对注销）：记录暂停位，供 Toast/Loading 计时冻结消费。
        /// </summary>
        /// <param name="isPaused">是否暂停。</param>
        internal void OnApplicationPause(bool isPaused)
        {
            _isApplicationPaused = isPaused;
        }

        /// <summary>
        /// 主场景切换（场景服务实例事件）：清空停放缓存。
        /// </summary>
        /// <param name="sceneName">场景名（未使用）。</param>
        private void OnMainSceneChanged(string sceneName)
        {
            TrimCache();
            _toast?.ClearAll();
        }

        /// <summary>测试接缝：无场景服务实例时直接驱动主场景切换处理。</summary>
        /// <param name="sceneName">场景名（未使用）。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Internal_NotifyMainSceneChanged(string sceneName) => OnMainSceneChanged(sceneName);

        /// <summary>
        /// 低内存（与 AssetService 同构直连 Application.lowMemory）：清空停放缓存。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void OnLowMemory()
        {
            TrimCache();
        }

        /// <summary>
        /// 清空停放缓存：销毁全部停放窗口；常驻窗口（<see cref="UIWindow.IsPersistent"/>）豁免。低内存与诊断操作共用此路径。
        /// </summary>
        public void TrimCache()
        {
            var parked = _ledger.GetParkedWindows();
            for (var i = 0; i < parked.Count; i++)
            {
                if (parked[i].IsPersistent)
                {
                    continue;
                }

                _closeCoordinator.DestroyParked(parked[i]);
            }
        }

        #endregion 生命周期 [LIFECYCLE]

        /// <inheritdoc />
        public bool IsUIObjectInteractable(GameObject uiObject, bool ignoreModal = false)
        {
            if (uiObject == null || !uiObject.activeInHierarchy)
            {
                return false;
            }

            if (!ignoreModal && IsBlockedByModal(uiObject))
            {
                return false;
            }

            return _input == null || !_input.PreventInteractionUI || IsCurrentModalObject(uiObject);
        }

        /// <inheritdoc />
        public bool IsBlockedByModal(GameObject uiObject)
        {
            return uiObject != null && CurrentModal != null && !IsCurrentModalObject(uiObject);
        }

        /// <summary>
        /// 判断对象是否属于当前模态窗的视图（视图根自身或其子物体）。
        /// </summary>
        /// <param name="uiObject">目标对象。</param>
        /// <returns>属于当前模态视图为真。</returns>
        private bool IsCurrentModalObject(GameObject uiObject)
        {
            return CurrentModal?.View is IUIViewHitTesting hit && hit.ContainsViewObject(uiObject);
        }

        /// <inheritdoc />
        public bool IsInteractionBlockedByModal =>
            (_input != null && _input.PreventInteractionUI) || CurrentModal != null;

        /// <inheritdoc />
        public void Close(string windowId)
        {
            var window = GetWindow(windowId);
            if (window != null)
            {
                CloseAsync(window.Handle).Forget();
            }
        }

        /// <inheritdoc />
        public void CloseAll()
        {
            var windows = _ledger.GetAllWindows();
            for (var i = 0; i < windows.Count; i++)
            {
                if (windows[i] != null)
                {
                    CloseAsync(windows[i].Handle).Forget();
                }
            }
        }

        /// <summary>
        /// 惰性初始化全部后端实例。
        /// </summary>
        private EUIErrorCode EnsureBackendsInitialized()
        {
            if (_backends.Count > 0)
            {
                return EUIErrorCode.None;
            }

            for (var i = 0; i < _backendFactories.Count; i++)
            {
                var backend = _backendFactories[i].Create();
                if (backend is IUILayerAware layerAware)
                {
                    layerAware.SetUILayer(_uiLayer);
                }

                var error = backend.Initialize();
                if (error != EUIErrorCode.None)
                {
                    backend.Shutdown();
                    // 部分初始化失败：逆序关停已建实例，避免调用方不调 OnShutdown 时泄漏。
                    for (var j = _backends.Count - 1; j >= 0; j--)
                    {
                        _backends[j].Shutdown();
                    }

                    _backends.Clear();
                    return error;
                }

                _backends.Add(backend);
            }

            return EUIErrorCode.None;
        }

        /// <summary>
        /// 解析后端：显式标识按 Descriptor.Id 匹配；空取默认标识，未指定取初始化顺序首个。
        /// </summary>
        /// <param name="backendId">后端标识；空取默认。</param>
        /// <returns>后端实例；无匹配为 <c>null</c>。</returns>
        private IUIBackend ResolveBackend(string backendId)
        {
            if (_isShutdown || EnsureBackendsInitialized() != EUIErrorCode.None)
            {
                return null;
            }
            if (_backends.Count == 0)
            {
                return null;
            }

            var requestedId = string.IsNullOrEmpty(backendId) ? _defaultBackendId : backendId;
            if (!string.IsNullOrEmpty(requestedId))
            {
                for (var i = 0; i < _backends.Count; i++)
                {
                    if (string.Equals(_backends[i].Descriptor.Id, requestedId, StringComparison.Ordinal))
                    {
                        return _backends[i];
                    }
                }

                // 显式标识未命中时必须失败；仅默认标识未命中时回退首个后端。
                return string.IsNullOrEmpty(backendId) ? _backends[0] : null;
            }

            return _backends[0];
        }

        /// <summary>
        /// 关停全部后端，仅供测试隔离使用。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ShutdownForTests()
        {
            OnShutdown();
        }

        /// <summary>
        /// 创建链接取消源；调用方令牌不可取消时返回关停源本身（稳态零分配）。
        /// </summary>
        /// <remarks>调用方须以 <c>linked == null</c> 区分是否 Dispose。</remarks>
        private CancellationTokenSource CreateLinkedCancellation(CancellationToken ct)
        {
            return ct.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(ct, _shutdownCancellation.Token)
                : null;
        }

        private static CancellationToken ResolveLinkedToken(CancellationTokenSource linked, CancellationToken fallback)
        {
            return linked != null ? linked.Token : fallback;
        }

        private void SynchronizeFocus(UIOpenResult result)
        {
            var focus = _focusCoordinator.CurrentFocus;
            if (result.IsSuccess && focus != null && !focus.OwnerHandle.Equals(result.WindowHandle))
            {
                _focusCoordinator.ClearFocus();
            }

            SynchronizeModalSuppression();
        }

        private void ClearFocusFor(UIWindowHandle handle)
        {
            var focus = _focusCoordinator.CurrentFocus;
            if (focus != null && focus.OwnerHandle.Equals(handle))
            {
                _focusCoordinator.ClearFocus();
            }

            SynchronizeModalSuppression();
        }

        /// <summary>
        /// 模态租约仲裁后同步后端级压制与输入模态位：有模态即压制下层，无模态即放开。
        /// </summary>
        /// <remarks>
        /// <see cref="Overlay"/> 后端不受模态压制（只叠渲染），其余后端在压制位翻转时收到一次
        /// <see cref="IUIBackend.SetInteractionBlocked"/>，用于压制账本之外的后端自有元素。
        /// 输入侧只同步模态位（<see cref="IInputService.SetUIModal"/>），不置 <see cref="IInputService.PreventInteractionUI"/>：
        /// UI 输入模块与输入后端共用动作资产，置位会禁用 UI Map，模态自身也收不到输入而无法关闭；
        /// 下层交互由账本逐窗 SetInteractable 压制。
        /// </remarks>
        private void SynchronizeModalSuppression()
        {
            var isBlocked = _ledger.CurrentModal != null;
            if (_input != null)
            {
                _input.SetUIModal(isBlocked);
            }
            if (isBlocked == _isInteractionBlocked)
            {
                return;
            }

            _isInteractionBlocked = isBlocked;
            for (var i = 0; i < _backends.Count; i++)
            {
                var backend = _backends[i];
                if (backend.Descriptor.HostMode == EUIHostMode.Overlay)
                {
                    continue;
                }

                backend.SetInteractionBlocked(isBlocked);
            }
        }

        /// <summary>
        /// 解析窗口资产地址：内置资源档取资源目录，其余向配置表后端的窗口地址能力要（与门面地址解析同口径）。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="fromResources">是否内置资源档。</param>
        /// <returns>资产地址；解析为空时由开窗协调器回退窗口自身地址。</returns>
        private string ResolveAssetLocation(string windowId, bool fromResources)
        {
            if (!fromResources)
            {
                return ResolveConfigWindowLocation(windowId);
            }

            var folder = UIServiceSettings.Instance.ResourcesFolder;
            return string.IsNullOrEmpty(folder) ? windowId : string.Concat(folder, "/", windowId);
        }

        /// <summary>
        /// 向配置表后端要窗口资产地址：按 <see cref="IConfigTableUIWindowCapability"/> 协商。
        /// </summary>
        /// <returns>解析出的地址；后端未注册或不提供该能力时提示一次并返回 <c>null</c>，表内没有该窗口时为 <c>null</c>。</returns>
        private string ResolveConfigWindowLocation(string windowId)
        {
            if (_configTable is IConfigTableUIWindowCapability windows)
            {
                _hasWarnedNoWindowCapability = false;
                return windows.TryGetUIWindowLocation(windowId, out var location) ? location : null;
            }

            if (!_hasWarnedNoWindowCapability)
            {
                _hasWarnedNoWindowCapability = true;
                var backend = _configTable == null ? "not registered" : _configTable.GetType().Name;
                LogUtility.Warning("UISERVICE: config table backend ({0}) provides no window-location capability; window '{1}' falls back to its own address.",
                    backend, windowId);
            }

            return null;
        }

        /// <summary>
        /// Moirai 本地化服务适配：经所属服务在 OnInit 解析的契约实例取文（未注册时降级为空文本）。
        /// </summary>
        private sealed class MoiraiLocalizationProvider : ILocalizationProvider
        {
            /// <summary>所属服务。</summary>
            private readonly DefaultUIBackend _service;

            /// <summary>
            /// 构造本地化提供器。
            /// </summary>
            /// <param name="service">所属服务。</param>
            public MoiraiLocalizationProvider(DefaultUIBackend service)
            {
                _service = service;
            }

            /// <inheritdoc />
            public string Get(string key)
            {
                if (string.IsNullOrEmpty(key))
                {
                    return key;
                }

                return _service._localization?.GetTextFromId(key);
            }
        }

        /// <summary>
        /// 导航开窗缝：页面导航经服务本体开/关窗。
        /// </summary>
        private sealed class ServiceNavigationOpener : IUINavigationOpener
        {
            /// <summary>所属服务。</summary>
            private readonly DefaultUIBackend _service;

            /// <summary>
            /// 构造导航开窗缝。
            /// </summary>
            /// <param name="service">所属服务。</param>
            public ServiceNavigationOpener(DefaultUIBackend service)
            {
                _service = service;
            }

            /// <inheritdoc />
            public UniTask<UIOpenResult> OpenAsync<TWindow, TArgs>(string windowId, TArgs args,
                CancellationToken ct) where TWindow : UIWindow, new()
            {
                return _service.OpenAsync<TWindow, TArgs>(windowId, args, default, ct);
            }

            /// <inheritdoc />
            public UniTask<UIOpenResult> OpenRouteAsync(string routeId, CancellationToken ct)
            {
                return _service.OpenAsync(new UIOpenRequest<UIEmptyArgs>(routeId, null, default), ct);
            }

            /// <inheritdoc />
            public UniTask<UIOpenResult> OpenRouteAsync<TArgs>(string routeId, TArgs args, CancellationToken ct)
                where TArgs : IUIParameterSet
            {
                return _service.OpenAsync(new UIOpenRequest<TArgs>(routeId, null, args), ct);
            }

            /// <inheritdoc />
            public UniTask<bool> CloseAsync(UIWindowHandle handle, CancellationToken ct)
            {
                var existed = _service.Ledger.TryGetByHandle(handle, out _);
                var closing = _service.CloseAsync(handle, default, ct);
                if (closing.Status == UniTaskStatus.Succeeded)
                {
                    return new UniTask<bool>(existed && !_service.Ledger.TryGetByHandle(handle, out _));
                }

                return AwaitCloseAsync(closing, existed, handle);
            }

            /// <summary>仅真正异步关窗（带过渡/装载中取消）进入的状态机。</summary>
            private async UniTask<bool> AwaitCloseAsync(UniTask closing, bool existed, UIWindowHandle handle)
            {
                await closing;
                return existed && !_service.Ledger.TryGetByHandle(handle, out _);
            }
        }
    }
}
