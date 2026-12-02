using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 开窗协调器：解析/复用 → 能力校验 → 构造 → 压栈 → 后端装载 → 状态迁移 → 诊断；任何预期失败回滚本次资源。
    /// </summary>
    /// <remarks>
    /// 后端装载失败以 <see cref="UIException"/> 或空视图表达，协调器统一映射为结构化错误码。<br />
    /// 类型化路径优先经 <see cref="UIWindowRegistry"/> 零反射工厂构造；未登记窗口回退泛型 <c>new TWindow()</c>（编译期构造，IL2CPP 同构）。
    /// </remarks>
    public sealed class UIOpenCoordinator
    {
        /// <summary>共享窗口栈。</summary>
        private readonly UIWindowLedger _ledger;

        /// <summary>UI 诊断。</summary>
        private readonly UIDiagnostics _diagnostics;

        /// <summary>默认后端解析器。</summary>
        private readonly Func<string, IUIBackend> _backendResolver;

        /// <summary>绑定作用域工厂。</summary>
        private readonly Func<IBindingScope> _bindingScopeFactory;

        /// <summary>地址解析回调：由服务层直连配置表/资源目录（旧 UIService.ResolveWindowLocation 同口径）。</summary>
        private readonly Func<string, bool, string> _resolveLocation;

        /// <summary>回退构造的全局窗口编号。</summary>
        private static int s_NextFallbackHandleId;

        /// <summary>
        /// 构造开窗协调器。
        /// </summary>
        /// <param name="ledger">共享窗口栈。</param>
        /// <param name="diagnostics">UI 诊断。</param>
        /// <param name="backendResolver">后端解析器：按标识取后端，空取默认。</param>
        /// <param name="bindingScopeFactory">绑定作用域工厂。</param>
        /// <param name="resolveLocation">可选地址解析回调；空值沿用窗口自身地址。</param>
        public UIOpenCoordinator(UIWindowLedger ledger, UIDiagnostics diagnostics,
            Func<string, IUIBackend> backendResolver, Func<IBindingScope> bindingScopeFactory,
            Func<string, bool, string> resolveLocation = null)
        {
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
            _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            _backendResolver = backendResolver ?? throw new ArgumentNullException(nameof(backendResolver));
            _bindingScopeFactory = bindingScopeFactory ?? throw new ArgumentNullException(nameof(bindingScopeFactory));
            _resolveLocation = resolveLocation;
        }

        /// <summary>
        /// 类型化开窗。
        /// </summary>
        /// <typeparam name="TWindow">窗口类型。</typeparam>
        /// <typeparam name="TArgs">参数类型。</typeparam>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="args">开窗参数。</param>
        /// <param name="backendId">显式后端标识；空取默认。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果。</returns>
        public async UniTask<UIOpenResult> OpenAsync<TWindow, TArgs>(string windowId, TArgs args,
            string backendId, CancellationToken ct) where TWindow : UIWindow, new()
        {
            if (string.IsNullOrEmpty(windowId))
            {
                return new UIOpenResult(EUIErrorCode.InvalidRequest, null);
            }

            if (_ledger.TryGet(windowId, out var existing))
            {
                // 在栈重开只覆盖载荷，不重走装载（对齐旧版 OnRefresh「同名窗再 Show 只覆盖载荷」口径）。
                (existing as IUIWindow<TArgs>)?.SetArgs(args);
                return new UIOpenResult(EUIErrorCode.None, existing);
            }

            var backend = _backendResolver(backendId);
            if (backend == null)
            {
                return new UIOpenResult(EUIErrorCode.BackendUnavailable, null);
            }

            if (_ledger.TryGetParked(windowId, out var parkedCandidate))
            {
                if (!UIBackendCatalog.HasCapabilities(backend.Descriptor.Capabilities,
                        parkedCandidate.RequiredCapabilities))
                {
                    return new UIOpenResult(EUIErrorCode.BackendCapabilityMissing, null);
                }

                var parked = _ledger.TakeParked(windowId);
                if (parked is IUIWindow<TArgs> typedParkedWindow)
                {
                    typedParkedWindow.SetArgs(args);
                }

                return await ReuseAsync(parked, backend);
            }

            var window = CreateWindow<TWindow>(windowId);
            if (window == null)
            {
                return new UIOpenResult(EUIErrorCode.InvalidRequest, null);
            }

            if (!UIBackendCatalog.HasCapabilities(backend.Descriptor.Capabilities, window.RequiredCapabilities))
            {
                return new UIOpenResult(EUIErrorCode.BackendCapabilityMissing, null);
            }

            if (window is IUIWindow<TArgs> typedWindow)
            {
                typedWindow.SetArgs(args);
            }

            return await OpenCoreAsync(window, windowId, backend, ct);
        }

        /// <summary>
        /// 动态路由开窗：按路由登记零反射构造窗口，泛型请求直传参数并校验参数类型。
        /// </summary>
        /// <param name="request">开窗请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果。</returns>
        public async UniTask<UIOpenResult> OpenDynamicAsync<TArgs>(UIOpenRequest<TArgs> request,
            CancellationToken ct) where TArgs : IUIParameterSet
        {
            if (string.IsNullOrEmpty(request.WindowId))
            {
                return new UIOpenResult(EUIErrorCode.InvalidRequest, null);
            }

            if (_ledger.TryGet(request.WindowId, out var existing))
            {
                // 在栈重开只覆盖载荷，不重走装载（对齐旧版 OnRefresh「同名窗再 Show 只覆盖载荷」口径）。
                (existing as IUIWindow<TArgs>)?.SetArgs(request.Parameters);
                return new UIOpenResult(EUIErrorCode.None, existing);
            }

            if (!UIRouteRegistry.TryResolve(request.WindowId, out var route) || route.WindowType == null)
            {
                return new UIOpenResult(EUIErrorCode.WindowNotFound, null);
            }

            if (route.ArgsType != typeof(TArgs))
            {
                return new UIOpenResult(EUIErrorCode.InvalidRequest, null);
            }

            var backend = _backendResolver(request.BackendId);
            if (backend == null)
            {
                return new UIOpenResult(EUIErrorCode.BackendUnavailable, null);
            }

            if (_ledger.TryGetParked(request.WindowId, out var parkedCandidate))
            {
                if (!UIBackendCatalog.HasCapabilities(backend.Descriptor.Capabilities,
                        parkedCandidate.RequiredCapabilities))
                {
                    return new UIOpenResult(EUIErrorCode.BackendCapabilityMissing, null);
                }

                var typedParkedWindow = parkedCandidate as IUIWindow<TArgs>;
                if (typedParkedWindow == null && typeof(TArgs) != typeof(UIEmptyArgs))
                {
                    return new UIOpenResult(EUIErrorCode.InvalidRequest, null);
                }

                var parkedWindow = _ledger.TakeParked(request.WindowId);
                typedParkedWindow?.SetArgs(request.Parameters);
                return await ReuseAsync(parkedWindow, backend);
            }

            if (!UIWindowRegistry.TryGetDescriptor(route.WindowType, out var descriptor)
                || !UIWindowRegistry.TryCreate(route.WindowType, descriptor, out var window))
            {
                return new UIOpenResult(EUIErrorCode.InvalidRequest, null);
            }

            var typedWindow = window as IUIWindow<TArgs>;
            if (typedWindow == null && typeof(TArgs) != typeof(UIEmptyArgs))
            {
                return new UIOpenResult(EUIErrorCode.InvalidRequest, null);
            }

            if (!string.Equals(window.WindowId, request.WindowId, StringComparison.Ordinal))
            {
                window.Initialize(window.Handle, request.WindowId, window.WindowLayer, window.AssetLocation,
                    window.FromResources, window.FullScreen);
            }

            if (!UIBackendCatalog.HasCapabilities(backend.Descriptor.Capabilities, window.RequiredCapabilities))
            {
                return new UIOpenResult(EUIErrorCode.BackendCapabilityMissing, null);
            }

            typedWindow?.SetArgs(request.Parameters);
            return await OpenCoreAsync(window, request.WindowId, backend, ct);
        }

        /// <summary>
        /// 复用停放窗口：压栈 → Parked→Opening→Opened → 视图重显；零装载零分配（稳态 0GC 路径）。
        /// </summary>
        /// <param name="parked">取出的停放窗口。</param>
        /// <param name="backend">目标后端。</param>
        /// <returns>开窗结果。</returns>
        private UniTask<UIOpenResult> ReuseAsync(UIWindow parked, IUIBackend backend)
        {
            if (!UIBackendCatalog.HasCapabilities(backend.Descriptor.Capabilities, parked.RequiredCapabilities))
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.BackendCapabilityMissing, null));
            }

            _ledger.Push(parked);
            try
            {
                parked.Runtime.TransitionTo(EUIWindowState.Opening);
                var scope = CreateBindingScope();
                parked.SetBindingScope(scope);
                (parked as IUIWindowLifecycle)?.BindView(parked.View, scope);
                parked.Runtime.TransitionTo(EUIWindowState.Opened);
                parked.View?.SetVisible(true);
                parked.Runtime.Visible = true;
                (parked as IUIWindowLifecycle)?.OnOpened();
                _diagnostics.OnWindowOpened();
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.None, parked));
            }
            catch (Exception)
            {
                Rollback(parked, EUIErrorCode.LoadFailed);
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.LoadFailed, null));
            }
        }

        /// <summary>
        /// 开窗主干：压栈 → 后端装载 → 状态迁移；失败回滚。
        /// </summary>
        /// <param name="window">已构造窗口。</param>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="backend">目标后端。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果。</returns>
        private async UniTask<UIOpenResult> OpenCoreAsync(UIWindow window, string windowId, IUIBackend backend,
            CancellationToken ct)
        {
            var epoch = window.EpochGuard.BeginTransition();
            _ledger.Push(window);
            try
            {
                // 服务层直连配置表/资源目录解析地址，解析失败回退到窗口自身登记的地址（旧 UIService.ResolveWindowLocation 同口径）。
                var assetLocation = _resolveLocation?.Invoke(windowId, window.FromResources);
                if (string.IsNullOrEmpty(assetLocation))
                {
                    assetLocation = window.AssetLocation;
                }

                var view = await backend.LoadViewAsync(
                    new UIViewLoadRequest(windowId, backend.Descriptor.Id, assetLocation,
                        window.FromResources), ct);
                // 被关窗/销毁接管的旧续体直接退出：此时状态已落终态，再走 Rollback 会对终态做非法迁移。
                if (!window.EpochGuard.IsCurrent(epoch))
                {
                    view?.Destroy();
                    return new UIOpenResult(EUIErrorCode.Cancelled, null);
                }

                ct.ThrowIfCancellationRequested();
                if (view == null)
                {
                    throw new UIException(EUIErrorCode.LoadFailed, $"UIOPEN: 视图装载返回空 '{windowId}'。");
                }

                window.SetView(view);
                view.SetDepth(window.Runtime.Depth);
                view.SetInteractable(window.Runtime.Interactable);
                // 新装载视图必须显式落地可见态与终值转场，避免依赖 prefab 默认 active/enabled。
                view.SetVisible(true);
                view.SnapTransition();
                window.Runtime.TransitionTo(EUIWindowState.Ready);
                window.Runtime.TransitionTo(EUIWindowState.Opening);
                var lifecycle = window as IUIWindowLifecycle;
                lifecycle?.OnViewReady(view);
                var scope = CreateBindingScope();
                window.SetBindingScope(scope);
                lifecycle?.BindView(view, scope);
                ct.ThrowIfCancellationRequested();

                // 开窗过渡：锁交互播完再落 Opened（调用方 OpenAsync 返回时窗口完全就绪）；
                // 失配（被关窗/重开接管）或异常退 Snap 终态，不再拆后续状态。
                var openTransition = (window as IUITransitionProvider)?.Transition;
                if (openTransition != null)
                {
                    window.Runtime.Interactable = false;
                    view.SetInteractable(false);
                    try
                    {
                        await openTransition.Play(true, ct);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception)
                    {
                        _diagnostics.OnWindowHookFailed();
                        try
                        {
                            openTransition.Snap(true);
                        }
                        catch (Exception)
                        {
                            _diagnostics.OnWindowHookFailed();
                        }
                    }

                    if (!window.EpochGuard.IsCurrent(epoch))
                    {
                        return new UIOpenResult(EUIErrorCode.Cancelled, null);
                    }

                    window.Runtime.Interactable = true;
                    view.SetInteractable(true);
                }

                window.Runtime.TransitionTo(EUIWindowState.Opened);
                window.Runtime.Visible = true;
                lifecycle?.OnOpened();
                _diagnostics.OnWindowOpened();
                return new UIOpenResult(EUIErrorCode.None, window);
            }
            catch (OperationCanceledException)
            {
                Rollback(window, EUIErrorCode.Cancelled);
                return new UIOpenResult(EUIErrorCode.Cancelled, null);
            }
            catch (UIException ex)
            {
                var errorCode = ex.ErrorCode == EUIErrorCode.None ? EUIErrorCode.LoadFailed : ex.ErrorCode;
                Rollback(window, errorCode);
                return new UIOpenResult(errorCode, null);
            }
            catch (Exception)
            {
                Rollback(window, EUIErrorCode.LoadFailed);
                return new UIOpenResult(EUIErrorCode.LoadFailed, null);
            }
        }

        /// <summary>构造窗口：登记窗口走零反射工厂，未登记窗口回退泛型构造。</summary>
        /// <typeparam name="TWindow">窗口类型。</typeparam>
        /// <param name="windowId">窗口标识。</param>
        /// <returns>已初始化身份的窗口；构造失败为 <c>null</c>。</returns>
        private UIWindow CreateWindow<TWindow>(string windowId) where TWindow : UIWindow, new()
        {
            UIWindow registered = null;
            if (UIWindowRegistry.TryGetDescriptor(typeof(TWindow), out var descriptor)
                && UIWindowRegistry.TryCreate(typeof(TWindow), descriptor, out registered))
            {
                if (!string.Equals(registered.WindowId, windowId, StringComparison.Ordinal))
                {
                    registered.Initialize(registered.Handle, windowId, registered.WindowLayer,
                        registered.AssetLocation, registered.FromResources, registered.FullScreen);
                }

                return registered;
            }

            var window = new TWindow();
            window.Initialize(new UIWindowHandle(Interlocked.Increment(ref s_NextFallbackHandleId), 1),
                windowId, (int)EUILayer.UI, windowId, false, false);
            // 未登记窗口按常规 UI 层派生模态档（对齐注册表解析口径）。
            window.SetModal(true);
            return window;
        }

        /// <summary>创建窗口绑定作用域；工厂返回空视为动态绑定不可用。</summary>
        private IBindingScope CreateBindingScope()
        {
            var scope = _bindingScopeFactory();
            return scope ?? throw new UIException(EUIErrorCode.DynamicBindingUnavailable,
                "UIOPEN: 绑定作用域工厂返回空。");
        }

        /// <summary>回滚失败的开窗：出栈、解绑、销毁视图、落失败终态并记诊断。</summary>
        private void Rollback(UIWindow window, EUIErrorCode errorCode)
        {
            _ledger.Pop(window.Handle);
            window.ReleaseBindingScope();
            window.View?.Destroy();
            window.SetView(null);
            var terminalState = errorCode == EUIErrorCode.Cancelled
                ? EUIWindowState.Cancelled
                : EUIWindowState.Failed;
            window.Runtime.TransitionTo(terminalState);
            try
            {
                (window as IUIWindowLifecycle)?.OnOpenFailed();
            }
            catch (Exception)
            {
                _diagnostics.OnWindowHookFailed();
            }

            _diagnostics.OnWindowOpenFailed();
        }
    }
}
