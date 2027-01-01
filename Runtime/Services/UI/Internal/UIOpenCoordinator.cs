using System;
using System.Collections.Generic;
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
    /// 类型化路径优先经 <see cref="UIWindowRegistry"/> 零反射工厂构造；未登记窗口回退泛型 <c>new TWindow()</c>（编译期构造，IL2CPP 同构）。<br />
    /// 同 Key 并发：装载中的窗口不被当作已开启，后来者等待同一在途开窗并共享最终结果。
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

        /// <summary>地址解析回调：由服务层直连配置表/资源目录（与门面地址解析同口径）。</summary>
        private readonly Func<string, bool, string> _resolveLocation;

        /// <summary>转场超时调度；空表示不限时。</summary>
        private readonly UITransitionTimeoutScheduler _transitionTimeout;

        /// <summary>装载超时调度；空表示不限时。</summary>
        private readonly UITransitionTimeoutScheduler _loadTimeout;

        /// <summary>窗口上下文的 UI 服务来源。</summary>
        private readonly IUIService _contextUI;

        /// <summary>等待者取消回调：静态委托配引用 state，避免每次登记分配闭包。</summary>
        private static readonly Action<object> s_LeaveOpenWaiter = state => ((UIWindowOpenWaiter)state).Leave();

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
        /// <param name="transitionTimeout">转场超时调度；空表示不限时。</param>
        /// <param name="contextUI">窗口上下文的 UI 服务来源。</param>
        /// <param name="loadTimeout">装载超时调度；空表示不限时。</param>
        public UIOpenCoordinator(UIWindowLedger ledger, UIDiagnostics diagnostics,
            Func<string, IUIBackend> backendResolver, Func<IBindingScope> bindingScopeFactory,
            Func<string, bool, string> resolveLocation = null,
            UITransitionTimeoutScheduler transitionTimeout = null, IUIService contextUI = null,
            UITransitionTimeoutScheduler loadTimeout = null)
        {
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
            _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            _backendResolver = backendResolver ?? throw new ArgumentNullException(nameof(backendResolver));
            _bindingScopeFactory = bindingScopeFactory ?? throw new ArgumentNullException(nameof(bindingScopeFactory));
            _resolveLocation = resolveLocation;
            _transitionTimeout = transitionTimeout;
            _contextUI = contextUI;
            _loadTimeout = loadTimeout;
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
        public UniTask<UIOpenResult> OpenAsync<TWindow, TArgs>(string windowId, TArgs args,
            string backendId, CancellationToken ct) where TWindow : UIWindow, new()
        {
            if (string.IsNullOrEmpty(windowId))
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.InvalidRequest, null));
            }

            if (_ledger.TryGetEntry(windowId, out var entry))
            {
                if (!IsArgsCompatible<TArgs>(entry.Window))
                {
                    return UniTask.FromResult(new UIOpenResult(EUIErrorCode.InvalidRequest, null));
                }

                if (entry.IsClosing)
                {
                    return WaitCloseThenOpenAsync<TWindow, TArgs>(entry, windowId, args, backendId, ct);
                }

                if (entry.IsOpening)
                {
                    // 参数 last-wins：装载完成前只保留最终版本。
                    (entry.Window as IUIWindow<TArgs>)?.SetArgs(args);
                    return JoinOpenAsync(entry, ct);
                }

                // 同步快路径：已开启窗口仅覆盖载荷；不进入 async 状态机，Debug/Release 均零分配。
                (entry.Window as IUIWindow<TArgs>)?.SetArgs(args);
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.None, entry.Window));
            }

            var backend = _backendResolver(backendId);
            if (backend == null)
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.BackendUnavailable, null));
            }

            if (_ledger.TryGetParked(windowId, out var parkedCandidate))
            {
                if (!IsArgsCompatible<TArgs>(parkedCandidate)
                    || !UIBackendCatalog.HasCapabilities(backend.Descriptor.Capabilities,
                        parkedCandidate.RequiredCapabilities))
                {
                    return UniTask.FromResult(new UIOpenResult(EUIErrorCode.BackendCapabilityMissing, null));
                }

                var parked = _ledger.TakeParked(windowId);
                (parked as IUIWindow<TArgs>)?.SetArgs(args);
                return ReuseAsync(parked, backend, _contextUI, ct);
            }

            var window = CreateWindow<TWindow>(windowId);
            if (window == null || !IsArgsCompatible<TArgs>(window))
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.InvalidRequest, null));
            }

            if (!UIBackendCatalog.HasCapabilities(backend.Descriptor.Capabilities, window.RequiredCapabilities))
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.BackendCapabilityMissing, null));
            }

            (window as IUIWindow<TArgs>)?.SetArgs(args);
            return OpenCoreAsync(window, windowId, backend, ct);
        }

        /// <summary>
        /// 动态路由开窗：按路由登记零反射构造窗口，泛型请求直传参数并校验参数类型。
        /// </summary>
        /// <param name="request">开窗请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果。</returns>
        public UniTask<UIOpenResult> OpenDynamicAsync<TArgs>(UIOpenRequest<TArgs> request,
            CancellationToken ct) where TArgs : IUIParameterSet
        {
            if (string.IsNullOrEmpty(request.WindowId))
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.InvalidRequest, null));
            }

            if (_ledger.TryGetEntry(request.WindowId, out var entry))
            {
                if (!IsArgsCompatible<TArgs>(entry.Window))
                {
                    return UniTask.FromResult(new UIOpenResult(EUIErrorCode.InvalidRequest, null));
                }

                if (entry.IsClosing)
                {
                    return WaitCloseThenOpenDynamicAsync<TArgs>(entry, request, ct);
                }

                if (entry.IsOpening)
                {
                    (entry.Window as IUIWindow<TArgs>)?.SetArgs(request.Parameters);
                    return JoinOpenAsync(entry, ct);
                }

                (entry.Window as IUIWindow<TArgs>)?.SetArgs(request.Parameters);
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.None, entry.Window));
            }

            if (!UIRouteRegistry.TryResolve(request.WindowId, out var route) || route.WindowType == null)
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.WindowNotFound, null));
            }

            if (route.ArgsType != typeof(TArgs))
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.InvalidRequest, null));
            }

            var backend = _backendResolver(request.BackendId);
            if (backend == null)
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.BackendUnavailable, null));
            }

            if (_ledger.TryGetParked(request.WindowId, out var parkedCandidate))
            {
                if (!IsArgsCompatible<TArgs>(parkedCandidate)
                    || !UIBackendCatalog.HasCapabilities(backend.Descriptor.Capabilities,
                        parkedCandidate.RequiredCapabilities))
                {
                    return UniTask.FromResult(new UIOpenResult(EUIErrorCode.BackendCapabilityMissing, null));
                }

                var parkedWindow = _ledger.TakeParked(request.WindowId);
                (parkedWindow as IUIWindow<TArgs>)?.SetArgs(request.Parameters);
                return ReuseAsync(parkedWindow, backend, _contextUI, ct);
            }

            if (!UIWindowRegistry.TryGetDescriptor(route.WindowType, out var descriptor)
                || !UIWindowRegistry.TryCreate(route.WindowType, descriptor, out var window))
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.InvalidRequest, null));
            }

            if (!IsArgsCompatible<TArgs>(window))
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.InvalidRequest, null));
            }

            if (!string.Equals(window.WindowId, request.WindowId, StringComparison.Ordinal))
            {
                window.Initialize(window.Handle, request.WindowId, window.WindowLayer, window.AssetLocation,
                    window.FromResources, window.FullScreen);
            }

            if (!UIBackendCatalog.HasCapabilities(backend.Descriptor.Capabilities, window.RequiredCapabilities))
            {
                return UniTask.FromResult(new UIOpenResult(EUIErrorCode.BackendCapabilityMissing, null));
            }

            (window as IUIWindow<TArgs>)?.SetArgs(request.Parameters);
            return OpenCoreAsync(window, request.WindowId, backend, ct);
        }

        /// <summary>空参数类型缓存：字段全空的值类型视为空参数（与 <see cref="UIEmptyArgs"/> 同规则）。</summary>
        private static readonly Dictionary<Type, bool> s_EmptyArgsTypes = new Dictionary<Type, bool>(16);

        /// <summary>
        /// 统一参数契约校验：窗口实现 <see cref="IUIWindow{TArgs}"/>，或请求为无参结构（字段全空，
        /// 与 <see cref="UIEmptyArgs"/> 同规则）；其余组合为无效请求，禁止静默吞参。
        /// </summary>
        /// <typeparam name="TArgs">参数类型。</typeparam>
        /// <param name="window">目标窗口。</param>
        /// <returns>参数契约兼容时为真。</returns>
        private static bool IsArgsCompatible<TArgs>(UIWindow window)
        {
            return window is IUIWindow<TArgs> || IsEmptyArgsType(typeof(TArgs));
        }

        /// <summary>
        /// 判断参数类型是否为空参数：非类、无任何实例字段；结果按类型缓存。
        /// </summary>
        /// <param name="argsType">参数类型。</param>
        /// <returns>空参数时为真。</returns>
        private static bool IsEmptyArgsType(Type argsType)
        {
            if (argsType == typeof(UIEmptyArgs))
            {
                return true;
            }

            if (!s_EmptyArgsTypes.TryGetValue(argsType, out var isEmpty))
            {
                // 主线程契约：账本与协调器同口径，缓存无需并发保护。
                isEmpty = !argsType.IsClass && !argsType.IsInterface
                    && argsType.GetFields(System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.Public
                        | System.Reflection.BindingFlags.NonPublic).Length == 0;
                s_EmptyArgsTypes[argsType] = isEmpty;
            }

            return isEmpty;
        }

        /// <summary>
        /// 同 Key 窗口正在关闭：等待终止后按新开窗重新走完整流程；等待被取消则直接结算 Cancelled。
        /// </summary>
        private async UniTask<UIOpenResult> WaitCloseThenOpenAsync<TWindow, TArgs>(UIWindowEntry entry,
            string windowId, TArgs args, string backendId, CancellationToken ct) where TWindow : UIWindow, new()
        {
            if (!await WaitCloseAsync(entry, ct))
            {
                return new UIOpenResult(EUIErrorCode.Cancelled, null);
            }

            return await OpenAsync<TWindow, TArgs>(windowId, args, backendId, ct);
        }

        /// <summary>
        /// 动态路由下同 Key 窗口正在关闭：等待终止后按新开窗重新走完整流程。
        /// </summary>
        private async UniTask<UIOpenResult> WaitCloseThenOpenDynamicAsync<TArgs>(UIWindowEntry entry,
            UIOpenRequest<TArgs> request, CancellationToken ct) where TArgs : IUIParameterSet
        {
            if (!await WaitCloseAsync(entry, ct))
            {
                return new UIOpenResult(EUIErrorCode.Cancelled, null);
            }

            return await OpenDynamicAsync(request, ct);
        }

        /// <summary>
        /// 加入在途开窗：登记等待者，等待共享完成源；调用方取消只放弃等待，返回 Cancelled。
        /// </summary>
        /// <param name="entry">栈内条目。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>共享的最终开窗结果。</returns>
        private static async UniTask<UIOpenResult> JoinOpenAsync(UIWindowEntry entry, CancellationToken ct)
        {
            var waiter = entry.JoinOpenWaiter();
            CancellationTokenRegistration registration = default;
            if (ct.CanBeCanceled)
            {
                registration = ct.Register(s_LeaveOpenWaiter, waiter);
            }

            try
            {
                if (!ct.CanBeCanceled)
                {
                    return await waiter.Completion.Task;
                }

                var (hasResult, result) = await UniTask.WhenAny(waiter.Completion.Task,
                    UniTask.WaitUntilCanceled(ct));
                return hasResult ? result : new UIOpenResult(EUIErrorCode.Cancelled, null);
            }
            finally
            {
                registration.Dispose();
                waiter.Leave();
            }
        }

        /// <summary>
        /// 等待在途关闭终止；调用方取消时返回假。
        /// </summary>
        /// <param name="entry">栈内条目。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>关闭已终止为真；等待被取消为假。</returns>
        private static async UniTask<bool> WaitCloseAsync(UIWindowEntry entry, CancellationToken ct)
        {
            var completion = entry.CloseCompletion;
            if (completion == null)
            {
                return true;
            }

            if (!ct.CanBeCanceled)
            {
                await completion.Task;
                return true;
            }

            var winIndex = await UniTask.WhenAny(completion.Task, UniTask.WaitUntilCanceled(ct));
            return winIndex == 0;
        }

        /// <summary>
        /// 复用停放窗口：压栈 → Parked→Opening→Opened → 视图重显；视图零装载，上下文与绑定作用域按需重建。
        /// </summary>
        /// <param name="parked">取出的停放窗口。</param>
        /// <param name="backend">目标后端。</param>
        /// <returns>开窗结果。</returns>
        private async UniTask<UIOpenResult> ReuseAsync(UIWindow parked, IUIBackend backend, IUIService contextUI,
            CancellationToken ct)
        {
            if (!UIBackendCatalog.HasCapabilities(backend.Descriptor.Capabilities, parked.RequiredCapabilities))
            {
                return new UIOpenResult(EUIErrorCode.BackendCapabilityMissing, null);
            }

            // 上下文一生仅附着一次（AttachContext 自带守卫），已有上下文时不再构造丢弃。
            if (contextUI != null && parked.Context == null)
            {
                parked.AttachContext(new UIWindowContext(contextUI, parked.Handle,
                    ResolveWidgetHost(backend), parked.LifetimeToken));
            }

            _ledger.Push(parked);
            var epoch = parked.EpochGuard.BeginTransition();
            try
            {
                parked.Runtime.TransitionTo(EUIWindowState.Opening);
                if (parked is IUIWindowBinding binding)
                {
                    var scope = CreateBindingScope();
                    parked.SetBindingScope(scope);
                    binding.BindView(parked.View, scope);
                }

                // 静态数据填充：与 BindView 同批次、早于 SetVisible；停放复用路径。
                // 无条件派发，不要求窗口实现 IUIWindowBinding。
                (parked as IUIWindowLifecycle)?.OnDataFill();

                // 先显示视图根节点再播过渡，确保 F_Player 等预制体反馈协程可在激活对象上运行。
                parked.View?.SetVisible(true);

                // 与首次装载同口径：复用停放窗口同样播放开窗过渡，避免跳过淡入或遗留关窗终态。
                var openTransition = (parked as IUITransitionProvider)?.Transition;
                if (openTransition != null)
                {
                    parked.Runtime.Interactable = false;
                    parked.View?.SetInteractable(false);

                    var snapRequired = false;
                    try
                    {
                        if (_transitionTimeout != null && _transitionTimeout.TimeoutSeconds > 0f)
                        {
                            var timeout = _transitionTimeout.Begin();
                            int winner;
                            try
                            {
                                winner = await UniTask.WhenAny(openTransition.Play(true, ct),
                                    timeout.Completion.Task);
                            }
                            finally
                            {
                                timeout.End();
                            }

                            if (winner == 1)
                            {
                                _diagnostics.OnTransitionTimeout(parked.WindowId);
                                snapRequired = true;
                            }
                        }
                        else
                        {
                            await openTransition.Play(true, ct);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception)
                    {
                        _diagnostics.OnWindowHookFailed(parked.WindowId);
                        snapRequired = true;
                    }

                    if (snapRequired)
                    {
                        try
                        {
                            openTransition.Snap(true);
                        }
                        catch (Exception)
                        {
                            _diagnostics.OnWindowHookFailed(parked.WindowId);
                        }
                    }

                    if (!parked.EpochGuard.IsCurrent(epoch))
                    {
                        return new UIOpenResult(EUIErrorCode.Cancelled, null);
                    }

                    parked.Runtime.Interactable = true;
                    parked.View?.SetInteractable(true);
                }

                parked.Runtime.TransitionTo(EUIWindowState.Opened);
                parked.Runtime.Visible = true;
                (parked as IUIWindowLifecycle)?.OnOpened();
                (parked as IUIWindowActivation)?.OnActivated();
                _diagnostics.OnWindowOpened(parked.WindowId);
                return new UIOpenResult(EUIErrorCode.None, parked);
            }
            catch (OperationCanceledException)
            {
                Rollback(parked, EUIErrorCode.Cancelled);
                return new UIOpenResult(EUIErrorCode.Cancelled, null);
            }
            catch (Exception)
            {
                Rollback(parked, EUIErrorCode.LoadFailed);
                return new UIOpenResult(EUIErrorCode.LoadFailed, null);
            }
        }

        /// <summary>
        /// 开窗主干：压栈并登记在途开窗 → 后端装载 → 状态迁移；失败回滚，结算全部等待者。
        /// </summary>
        /// <param name="window">已构造窗口。</param>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="backend">目标后端。</param>
        /// <param name="ct">首个请求的取消令牌；仅在其为最后一个等待者时取消装载。</param>
        /// <returns>开窗结果。</returns>
        private async UniTask<UIOpenResult> OpenCoreAsync(UIWindow window, string windowId, IUIBackend backend,
            CancellationToken ct)
        {
            var entry = _ledger.Push(window);
            entry.BeginOpen();
            var initiator = entry.JoinOpenWaiter();
            CancellationTokenRegistration registration = default;
            if (ct.CanBeCanceled)
            {
                registration = ct.Register(s_LeaveOpenWaiter, initiator);
            }

            try
            {
                DriveOpenAsync(window, windowId, backend, entry).Forget();
                if (!ct.CanBeCanceled)
                {
                    return await initiator.Completion.Task;
                }

                var (hasResult, result) = await UniTask.WhenAny(initiator.Completion.Task,
                    UniTask.WaitUntilCanceled(ct));
                return hasResult ? result : new UIOpenResult(EUIErrorCode.Cancelled, null);
            }
            finally
            {
                registration.Dispose();
                initiator.Leave();
            }
        }

        /// <summary>
        /// 装载驱动：独立于首个请求的取消语义推进装载，结算时唤醒全部仍在等待的请求者。
        /// </summary>
        /// <param name="window">已压栈窗口。</param>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="backend">目标后端。</param>
        /// <param name="entry">窗口的栈条目（共享装载令牌与关闭请求）。</param>
        private async UniTaskVoid DriveOpenAsync(UIWindow window, string windowId, IUIBackend backend,
            UIWindowEntry entry)
        {
            UIOpenResult result = default;
            try
            {
                result = await LoadAndOpenAsync(window, windowId, backend, entry, entry.OpenLoadToken);
            }
            finally
            {
                entry.EndOpen(result);
            }
        }

        /// <summary>
        /// 装载与开启：后端装载 → 绑定 → 开窗过渡 → Opened；每个 await 后校验代次、取消与关闭请求。
        /// </summary>
        /// <param name="window">已压栈窗口。</param>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="backend">目标后端。</param>
        /// <param name="entry">窗口的栈条目（读取关闭请求）。</param>
        /// <param name="ct">共享装载取消令牌。</param>
        /// <returns>开窗结果。</returns>
        private async UniTask<UIOpenResult> LoadAndOpenAsync(UIWindow window, string windowId, IUIBackend backend,
            UIWindowEntry entry, CancellationToken ct)
        {
            if (_contextUI != null)
            {
                window.AttachContext(new UIWindowContext(_contextUI, window.Handle,
                    ResolveWidgetHost(backend), window.LifetimeToken));
            }

            var epoch = window.EpochGuard.BeginTransition();
            try
            {
                // 服务层直连配置表/资源目录解析地址，解析失败回退到窗口自身登记的地址（与门面地址解析同口径）。
                var assetLocation = _resolveLocation?.Invoke(windowId, window.FromResources);
                if (string.IsNullOrEmpty(assetLocation))
                {
                    assetLocation = window.AssetLocation;
                }

                var view = await LoadViewWithTimeoutAsync(backend,
                    new UIViewLoadRequest(windowId, backend.Descriptor.Id, assetLocation,
                        window.FromResources), ct, entry.CancelOpenLoad);

                // 装载期间收到关闭请求：不显示、不绑定，直接回滚并交由关窗任务收尾。
                if (entry.CloseRequested)
                {
                    view?.Destroy();
                    Rollback(window, EUIErrorCode.Cancelled);
                    MaybeCompleteClose(entry, window);
                    return new UIOpenResult(EUIErrorCode.Cancelled, null);
                }

                // 被关窗/销毁接管的旧续体直接退出：此时状态已落终态，再走 Rollback 会对终态做非法迁移。
                if (!window.EpochGuard.IsCurrent(epoch))
                {
                    view?.Destroy();
                    return new UIOpenResult(EUIErrorCode.Cancelled, null);
                }

                if (ct.IsCancellationRequested)
                {
                    // 取消已到手：视图尚未交给窗口，必须在回滚前显式销毁，避免装载成果泄漏。
                    view?.Destroy();
                    ct.ThrowIfCancellationRequested();
                }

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
                if (window is IUIWindowBinding binding)
                {
                    var scope = CreateBindingScope();
                    window.SetBindingScope(scope);
                    binding.BindView(view, scope);
                }

                // 静态数据填充：与 BindView 同批次、早于开窗过渡；首次装载路径。
                // 无条件派发，不要求窗口实现 IUIWindowBinding，避免为空转 scope 付出分配。
                lifecycle?.OnDataFill();

                ct.ThrowIfCancellationRequested();

                // 开窗过渡：锁交互播完再落 Opened（调用方 OpenAsync 返回时窗口完全就绪）；
                // 失配（被关窗/重开接管）或异常退 Snap 终态，不再拆后续状态。
                var openTransition = (window as IUITransitionProvider)?.Transition;
                if (openTransition != null)
                {
                    window.Runtime.Interactable = false;
                    view.SetInteractable(false);

                    // 开窗过渡：超时/异常退 Snap 终态，不让窗口卡在 Opening。
                    var snapRequired = false;
                    try
                    {
                        if (_transitionTimeout != null && _transitionTimeout.TimeoutSeconds > 0f)
                        {
                            var timeout = _transitionTimeout.Begin();
                            int winner;
                            try
                            {
                                winner = await UniTask.WhenAny(openTransition.Play(true, ct),
                                    timeout.Completion.Task);
                            }
                            finally
                            {
                                timeout.End();
                            }

                            if (winner == 1)
                            {
                                _diagnostics.OnTransitionTimeout(window.WindowId);
                                snapRequired = true;
                            }
                        }
                        else
                        {
                            await openTransition.Play(true, ct);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception)
                    {
                        _diagnostics.OnWindowHookFailed(window.WindowId);
                        snapRequired = true;
                    }

                    if (snapRequired)
                    {
                        try
                        {
                            openTransition.Snap(true);
                        }
                        catch (Exception)
                        {
                            _diagnostics.OnWindowHookFailed(window.WindowId);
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
                (window as IUIWindowActivation)?.OnActivated();
                _diagnostics.OnWindowOpened(window.WindowId);
                return new UIOpenResult(EUIErrorCode.None, window);
            }
            catch (OperationCanceledException)
            {
                Rollback(window, EUIErrorCode.Cancelled);
                MaybeCompleteClose(entry, window);
                return new UIOpenResult(EUIErrorCode.Cancelled, null);
            }
            catch (UIException ex)
            {
                var errorCode = ex.ErrorCode == EUIErrorCode.None ? EUIErrorCode.LoadFailed : ex.ErrorCode;
                Rollback(window, errorCode);
                MaybeCompleteClose(entry, window);
                return new UIOpenResult(errorCode, null);
            }
            catch (Exception)
            {
                Rollback(window, EUIErrorCode.LoadFailed);
                MaybeCompleteClose(entry, window);
                return new UIOpenResult(EUIErrorCode.LoadFailed, null);
            }
        }

        /// <summary>
        /// 装载回滚后结算装载期间登记的关闭请求：仅当窗口已落回滚终态时唤醒关窗等待者。
        /// </summary>
        /// <param name="entry">窗口条目。</param>
        /// <param name="window">目标窗口。</param>
        private static void MaybeCompleteClose(UIWindowEntry entry, UIWindow window)
        {
            if (!entry.CloseRequested)
            {
                return;
            }

            var state = window.Runtime.State;
            if (state is EUIWindowState.Cancelled or EUIWindowState.Failed)
            {
                entry.CompleteClose();
            }
        }

        /// <summary>
        /// 构造窗口：登记窗口走零反射工厂，未登记窗口回退泛型构造。
        /// </summary>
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

        /// <summary>
        /// 创建窗口绑定作用域；工厂返回空视为动态绑定不可用。
        /// </summary>
        private IBindingScope CreateBindingScope()
        {
            var scope = _bindingScopeFactory();
            return scope ?? throw new UIException(EUIErrorCode.DynamicBindingUnavailable,
                "UIOPEN: 绑定作用域工厂返回空。");
        }

        /// <summary>
        /// 装载视图并施加装载超时：超时取消共享装载、异步收尾已装载视图并按 LoadFailed 失败。
        /// </summary>
        /// <param name="backend">目标后端。</param>
        /// <param name="request">视图装载请求。</param>
        /// <param name="ct">共享装载令牌。</param>
        /// <param name="cancelLoad">超时接管回调（取消共享装载）；可为空。</param>
        /// <returns>装载完成的视图。</returns>
        private async UniTask<IUIView> LoadViewWithTimeoutAsync(IUIBackend backend, UIViewLoadRequest request,
            CancellationToken ct, Action cancelLoad)
        {
            if (_loadTimeout == null || _loadTimeout.TimeoutSeconds <= 0f)
            {
                return await backend.LoadViewAsync(request, ct);
            }

            var loadTask = backend.LoadViewAsync(request, ct);
            bool hasView;
            IUIView view;
            var timeout = _loadTimeout.Begin();
            try
            {
                (hasView, view) = await UniTask.WhenAny(loadTask, timeout.Completion.Task);
            }
            finally
            {
                timeout.End();
            }

            if (hasView)
            {
                return view;
            }

            // 超时：取消共享装载并异步收尾；后端不观察令牌时仍会销毁迟到的视图。
            cancelLoad?.Invoke();
            DestroyWhenLoadedAsync(loadTask).Forget();
            throw new UIException(EUIErrorCode.LoadFailed,
                $"UIOPEN: 视图装载超时（>{_loadTimeout.TimeoutSeconds:0.#}s）。");
        }

        /// <summary>
        /// 超时分支的装载收尾：等待迟到的装载结果并销毁视图；异常吞掉，仅用于杜绝视图泄漏。
        /// </summary>
        /// <param name="loadTask">已取消的在途装载。</param>
        private static async UniTaskVoid DestroyWhenLoadedAsync(UniTask<IUIView> loadTask)
        {
            try
            {
                var view = await loadTask;
                view?.Destroy();
            }
            catch (Exception)
            {
                // 超时分支已按失败结算，这里只负责资源收尾。
            }
        }

        /// <summary>
        /// 回滚失败的开窗：出栈、解绑、销毁视图、落失败终态并记诊断。
        /// </summary>
        private void Rollback(UIWindow window, EUIErrorCode errorCode)
        {
            _ledger.Pop(window.Handle);
            window.ReleaseBindingScope();
            window.View?.Destroy();
            window.SetView(null);
            window.CancelLifetime();
            if (window.Runtime.State is EUIWindowState.Destroyed or EUIWindowState.Failed
                or EUIWindowState.Cancelled)
            {
                // 关停已强制终止：迟到续体只补资源清理，不再迁移终态或重入钩子。
                return;
            }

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
                _diagnostics.OnWindowHookFailed(window.WindowId);
            }

            _diagnostics.OnWindowOpenFailed(window.WindowId, errorCode);
        }

        /// <summary>
        /// 解析后端子视图宿主；后端未实现该能力时为空。
        /// </summary>
        /// <param name="backend">目标后端。</param>
        /// <returns>子视图宿主。</returns>
        private static IUIWidgetHost ResolveWidgetHost(IUIBackend backend)
        {
            return backend is IUIHostProvider provider ? provider.Host as IUIWidgetHost : null;
        }

    }
}
