using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos
{
    /// <summary>
    /// 统一服务世界（可实例化容器），管理 App/Scene/Gameplay 三个固定作用域的完整生命周期。
    /// </summary>
    /// <remarks>
    /// 生命周期顺序：注册（两阶段，Register 仅入图）→ 初始化（<see cref="Initialize"/> 拓扑排序统一驱动 OnInit）→ 查找（跨作用域 3 槽内联， <br />
    /// Gameplay &gt; Scene &gt; <br />
    /// App）→ 轮询（固定序扁平直驱）→ 销毁（严格逆拓扑）。 <br />
    /// 可实例化：<c>new ServiceWorld()</c> 构造隔离世界（测试并行/沙盒）；进程默认世界经 <see cref="GameServices"/> 静态投影访问。 <br />
    /// 线程契约：默认世界的调用一律经 <see cref="GameServices"/> 投影并在编辑器/开发构建断言主线程；本类自身不做线程断言（可实例化世界的一个既定用途是并行测试）。
    /// </remarks>
    public sealed class ServiceWorld : IDisposable, IServiceContext, IServiceRegistryAccess
    {
        #region 常量 [CONSTANTS]

        private static readonly int s_ScopeCount = Enum.GetNames(typeof(EServiceScopeKind)).Length;

        #endregion

        #region 字段 [FIELDS]

        // 3-slot 固定数组（索引 = (int)EServiceScopeKind；固定序 App→Scene→Gameplay，零排序）
        private readonly ServiceScope[] _scopes = new ServiceScope[s_ScopeCount];

        // 跨作用域统一契约解析表：RuntimeTypeHandle → CrossScopeBindings（值类型 3 槽内联）
        // 与 ServiceScope._servicesByContract 的关系：本表是跨作用域视图，作用域表是同作用域 O(1) 视图——
        // 由容器统一维护（AddBinding/RemoveBinding），调用方不可见第二写入点。
        private readonly Dictionary<RuntimeTypeHandle, CrossScopeBindings> _bindingsByContract =
            new Dictionary<RuntimeTypeHandle, CrossScopeBindings>(ContractHandleComparer.Instance);

        // 待初始化服务（两阶段：Register 入图后挂起，Initialize 拓扑排序统一驱动）
        private readonly List<IService> _pendingInit = new List<IService>();

        // 待初始化契约 → 服务（含多契约绑定；Initialize 时据此构建拓扑索引）
        private readonly Dictionary<Type, IService> _pendingContracts = new Dictionary<Type, IService>();

        // 作用域订阅退订台账（EventBus.SubscribeScoped 登记）：kind → 退订动作列表（实例级化）。
        // 仅主线程读写：登记发生在订阅点、清空发生在容器关停（均主线程契约）；世界销毁只清理本世界登记。
        private readonly Dictionary<EServiceScopeKind, List<Action>> _scopedUnsubscribers =
            new Dictionary<EServiceScopeKind, List<Action>>(3);

        // UntrackPending 的批量摘键暂存（字典枚举期间不可改写自身）
        private readonly List<Type> _pendingContractScratch = new List<Type>();

        // 拦截器（实例级——隔离世界互不干扰）
        private readonly List<IServiceInterceptor> _interceptors = new List<IServiceInterceptor>();

        // 依赖元数据缓存（特性仅读取一次；主线程专用）
        private readonly Dictionary<Type, Type[]> _dependencyCache = new Dictionary<Type, Type[]>();

        private bool _initialized;
        private bool _initializing;
        private bool _disposed;
        private bool _shuttingDown;

        #endregion

        #region 属性 [PROPERTIES]

        /// <summary>世界是否已完成初始化（两阶段的第二阶段已提交）。</summary>
        public bool IsInitialized => _initialized;

        /// <summary>世界是否正在初始化中（重入守卫——初始化循环内触发的新注册由外层循环接管）。</summary>
        internal bool IsInitializing => _initializing;

        /// <summary>世界是否处于销毁中（<see cref="Dispose"/> / <see cref="DisposeAsync"/> 在途）。懒装配闸据此拒绝把后端注册回正在销毁的世界。</summary>
        /// <remarks>
        /// 单向标志：世界销毁一经开始不再复位；世界重建走新实例。 <br />
        /// 单个作用域关停（<see cref="ShutdownScope"/> / <see cref="ShutdownScopeAsync"/>）不置位——场景卸载后 App 世界仍在， <br />
        /// 未预热服务的首次装配与缓存失效重绑定必须照常可用。
        /// </remarks>
        public bool IsShuttingDown => _shuttingDown;

        /// <summary>App 作用域绑定版本：App 绑定新增/移除时递增（仅装配与注销期，不影响 Tick）。</summary>
        /// <remarks>
        /// 门面缓存（<c>AppServiceCache&lt;T&gt;</c>）的失效依据：默认世界引用 + 本版本号共同决定缓存是否仍有效。 <br />
        /// 多契约绑定一次注册可递增多次；同实例重复注册幂等，不递增。
        /// </remarks>
        public int AppBindingVersion { get; private set; }

        /// <summary>当前已注册的拦截器（只读视图）。</summary>
        public IReadOnlyList<IServiceInterceptor> Interceptors => _interceptors;

        /// <summary>是否存在已注册的拦截器。轮询帧边界据此跳过通知。</summary>
        internal bool HasInterceptors => _interceptors.Count > 0;

        // 重复契约处置策略（默认：开发期 Warn，发布期 Skip）
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private EDuplicateContractPolicy _duplicateContractPolicy = EDuplicateContractPolicy.Warn;
#else
        private EDuplicateContractPolicy _duplicateContractPolicy = EDuplicateContractPolicy.Skip;
#endif

        /// <summary>重复契约注册处置策略。仅作用于"同作用域内已占用契约再次显式注册不同实例"的场景。</summary>
        public EDuplicateContractPolicy DuplicateContractPolicy
        {
            get => _duplicateContractPolicy;
            set => _duplicateContractPolicy = value;
        }

        /// <summary>连续失败熔断默认阈值。</summary>
        internal const int DEFAULT_TICK_TRIP_THRESHOLD = 300;

        private int _tickFailureTripThreshold = DEFAULT_TICK_TRIP_THRESHOLD;

        /// <summary>轮询异常熔断阈值：同一服务在同一轮询类别连续异常达到该次数即被摘出对应轮询列表。</summary>
        /// <remarks>
        /// 世界级配置——隔离世界（并行测试/沙盒）各持一份，互不污染；重新注册服务即完全重置该服务的计数。
        /// </remarks>
        internal int TickFailureTripThreshold
        {
            get => _tickFailureTripThreshold;
            set => _tickFailureTripThreshold = value;
        }

        /// <summary>轮询异常回调：服务在某类轮询抛出时逐次调用（参数：服务实例、轮询方法名、原始异常）。</summary>
        /// <remarks>
        /// 世界级配置——隔离世界（并行测试/沙盒）各持一份；未设置时为空操作，不产生任何调用开销。 <br />
        /// 与日志、熔断、遥测相互独立：先记日志与回调，再按连续失败计数决定是否摘出轮询列表。 <br />
        /// 回调线程与轮询线程一致（主线程）；回调自身抛出的异常只记日志，不外溢到轮询循环。
        /// </remarks>
        public Action<IService, string, Exception> PollExceptionHandler { get; set; }

        /// <summary>
        /// 分发一次轮询异常给宿主回调（轮询循环内部入口）。
        /// </summary>
        /// <param name="service">抛出异常的服务实例。</param>
        /// <param name="methodName">轮询方法名（<c>Tick</c>/<c>FixedTick</c>/<c>LateTick</c>/<c>OnDrawGizmos</c>）。</param>
        /// <param name="exception">原始异常。</param>
        internal void NotifyPollException(IService service, string methodName, Exception exception)
        {
            var handler = PollExceptionHandler;
            if (handler == null) return;

            try
            {
                handler(service, methodName, exception);
            }
            catch (Exception ex)
            {
                LogUtility.Error("Poll exception handler threw while reporting '{0}' {1}:\n{2}",
                    service.GetType().FullName, methodName, ex);
            }
        }

        /// <summary>异步关闭预算（实例级）。默认世界由 <see cref="GameServices"/> 按 <see cref="GameAppSettings"/> 赋值；隔离世界可直接设置。</summary>
        public ShutdownBudget ShutdownBudget { get; set; } = ShutdownBudget.Default;

        #endregion

        #region 作用域访问 [SCOPE ACCESS]

        /// <summary>App 作用域是否活跃。</summary>
        public bool HasApp => HasScope(EServiceScopeKind.App);

        /// <summary>Scene 作用域是否活跃。</summary>
        public bool HasScene => HasScope(EServiceScopeKind.Scene);

        /// <summary>Gameplay 作用域是否活跃。</summary>
        public bool HasGameplay => HasScope(EServiceScopeKind.Gameplay);

        internal bool HasScope(EServiceScopeKind kind)
            => _scopes[(int)kind] != null && !_scopes[(int)kind].IsDisposed;

        internal ServiceScope EnsureScope(EServiceScopeKind kind)
        {
            int index = (int)kind;
            if (_scopes[index] == null || _scopes[index].IsDisposed)
                _scopes[index] = new ServiceScope(kind, kind.ToString(), this);

            return _scopes[index];
        }

        internal bool TryGetScope(EServiceScopeKind kind, out ServiceScope scope)
        {
            scope = _scopes[(int)kind];
            return scope != null && !scope.IsDisposed;
        }

        /// <summary>按作用域快照已注册服务（按注册序追加到调用方缓冲，不暴露内部列表）。</summary>
        internal void CollectRegisteredServices(EServiceScopeKind scope, List<IService> results)
        {
            if (results == null) return;
            if (TryGetScope(scope, out ServiceScope serviceScope))
            {
                serviceScope.SnapshotRegisteredServices(results);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IServiceRegistryAccess.SnapshotRegisteredServices(EServiceScopeKind scope, List<IService> results)
            => CollectRegisteredServices(scope, results);

        #endregion

        #region 拦截器 [INTERCEPTORS]

        /// <summary>
        /// 添加服务拦截器。按 <see cref="IServiceInterceptor.Priority"/> 降序插入。
        /// </summary>
        public void AddInterceptor(IServiceInterceptor interceptor)
        {
            if (interceptor == null) return;

            int priority = interceptor.Priority;
            int insertAt = _interceptors.Count;
            for (int i = 0; i < _interceptors.Count; i++)
            {
                if (priority > _interceptors[i].Priority) { insertAt = i; break; }
            }
            _interceptors.Insert(insertAt, interceptor);
        }

        /// <summary>
        /// 移除服务拦截器。
        /// </summary>
        public void RemoveInterceptor(IServiceInterceptor interceptor)
        {
            _interceptors.Remove(interceptor);
        }

        // 拦截器是横切观察者（日志、性能采样），其异常一律就地记录、不向宿主与被观察的服务传播：
        // 一个坏掉的采样器不该让整帧轮询或一次关闭流程半途而废，也不该吃掉其它拦截器的回调。
        // 唯一例外是 OnServiceRegistering——那是公开的否决通道，抛出即拒绝本次注册。
        internal void InvokeRegistering(IService service, Type contractType, EServiceScopeKind scope)
        {
            if (_interceptors.Count == 0) return;
            for (int i = 0; i < _interceptors.Count; i++)
                _interceptors[i].OnServiceRegistering(service, contractType, scope);
        }

        internal void InvokeRegistered(IService service, Type contractType, EServiceScopeKind scope)
        {
            for (int i = 0; i < _interceptors.Count; i++)
            {
                var interceptor = _interceptors[i];
                try { interceptor.OnServiceRegistered(service, contractType, scope); }
                catch (Exception ex) { LogInterceptorFailure(interceptor, nameof(IServiceInterceptor.OnServiceRegistered), ex); }
            }
        }

        internal void InvokeUnregistered(IService service)
        {
            for (int i = 0; i < _interceptors.Count; i++)
            {
                var interceptor = _interceptors[i];
                try { interceptor.OnServiceUnregistered(service); }
                catch (Exception ex) { LogInterceptorFailure(interceptor, nameof(IServiceInterceptor.OnServiceUnregistered), ex); }
            }
        }

        internal void InvokeShutdown(IService service)
        {
            if (_interceptors.Count == 0) return;
            for (int i = 0; i < _interceptors.Count; i++)
            {
                var interceptor = _interceptors[i];
                try { interceptor.OnServiceShutdown(service); }
                catch (Exception ex) { LogInterceptorFailure(interceptor, nameof(IServiceInterceptor.OnServiceShutdown), ex); }
            }
        }

        // 帧边界通知单独成方法：把异常边界留在小方法内，Tick 本体不带 try/catch。

        internal void InvokeBeforeScopeTick(EServiceScopeKind kind, float elapseSeconds, float realElapseSeconds)
        {
            for (int i = 0; i < _interceptors.Count; i++)
            {
                var interceptor = _interceptors[i];
                try { interceptor.OnBeforeScopeTick(kind, elapseSeconds, realElapseSeconds); }
                catch (Exception ex) { LogInterceptorFailure(interceptor, nameof(IServiceInterceptor.OnBeforeScopeTick), ex); }
            }
        }

        internal void InvokeAfterScopeTick(EServiceScopeKind kind, float elapseSeconds, float realElapseSeconds)
        {
            for (int i = 0; i < _interceptors.Count; i++)
            {
                var interceptor = _interceptors[i];
                try { interceptor.OnAfterScopeTick(kind, elapseSeconds, realElapseSeconds); }
                catch (Exception ex) { LogInterceptorFailure(interceptor, nameof(IServiceInterceptor.OnAfterScopeTick), ex); }
            }
        }

        private static void LogInterceptorFailure(IServiceInterceptor interceptor, string hook, Exception ex)
        {
            LogUtility.Error("Service interceptor '{0}' threw in {1}; the failure is isolated and does not reach the observed services:\n{2}",
                interceptor.GetType().FullName, hook, ex);
        }

        #endregion

        #region 注册 [REGISTRATION]

        /// <summary>
        /// 注册服务到指定作用域（两阶段第一阶段：仅入图，不初始化）。
        /// </summary>
        /// <remarks>
        /// 世界未初始化时服务挂入待初始化图，由 <see cref="Initialize"/> 按依赖拓扑统一驱动 OnInit。 <br />
        /// 世界已初始化时依赖必须已就绪（缺失即抛 <see cref="GameException"/>），服务立即 OnInit； <br />
        /// 实现 <see cref="IServiceInitializableAsync"/> 的服务禁止运行时注册（无法等待，fail-fast）。 <br />
        /// 迭代中（Tick）调用时默认延迟到本轮迭代结束后执行（<see cref="EDeferMode.Defer"/>）。
        /// </remarks>
        /// <typeparam name="T">服务具体类型（契约即类型本身）。</typeparam>
        /// <param name="scope">目标作用域。</param>
        /// <param name="service">要注册的服务实例。</param>
        /// <param name="deferMode">迭代中调用的延迟策略。</param>
        /// <returns>注册的服务实例（同实例重复注册幂等返回既有实例）。</returns>
        public T Register<T>(
            EServiceScopeKind scope,
            T service,
            EDeferMode deferMode = EDeferMode.Defer) where T : class, IService
        {
            return (T)Register(scope, typeof(T), service, deferMode);
        }

        /// <summary>
        /// 以显式契约类型注册服务实例（运行时 Type 版本）。
        /// </summary>
        /// <remarks>
        /// 同一实例可依次以多个契约注册（多契约绑定）——首个调用创建条目，后续调用仅附加契约句柄；依赖声明始终从 <c>service.GetType()</c> 实现类型读取。
        /// </remarks>
        /// <param name="scope">目标作用域。</param>
        /// <param name="contractType">契约类型（注册键与解析键）。</param>
        /// <param name="service">要注册的服务实例。</param>
        /// <param name="deferMode">迭代中调用的延迟策略。</param>
        /// <returns>注册的服务实例。</returns>
        public IService Register(
            EServiceScopeKind scope,
            Type contractType,
            IService service,
            EDeferMode deferMode = EDeferMode.Defer)
        {
            if (contractType == null) throw new ArgumentNullException(nameof(contractType));
            if (service == null) throw new ArgumentNullException(nameof(service));
            if (service is not IServiceLifecycle)
            {
                throw new GameException(StringUtility.Format(
                    "Service '{0}' cannot be registered: a bare IService implementation has no container-driven " +
                    "state machine, so it can never be reported as ready and its dependents would fail dependency " +
                    "validation. Derive it from ServiceBase (pure C#) or ServiceMono<TScope> (MonoBehaviour).",
                    service.GetType().FullName));
            }
            if (_disposed || _shuttingDown)
                throw new GameException("ServiceWorld has been disposed or is shutting down; registration is rejected.");

            ServiceScope targetScope = EnsureScope(scope);

            // 去重：契约已注册时按实例比对处置——不同实例抢占按策略，同实例静默幂等
            if (targetScope.TryGet(contractType, out IService existing))
            {
                if (!ReferenceEquals(existing, service))
                    ApplyDuplicateContractPolicy(scope, contractType, existing);
                return existing;
            }

            // 同实例已在本作用域以其他契约注册——仅附加新契约绑定
            if (targetScope.Contains(service))
            {
                targetScope.BindAdditionalContractRuntime(contractType, service, deferMode);
                (service as IServiceContextAware)?.SetContext(this);
                return service;
            }

            if (_initialized)
            {
                // 运行时注册：依赖必须已就绪（拓扑位置即末尾追加），立即初始化
                ValidateDependenciesReady(contractType, service.GetType());

                if (service is IServiceInitializableAsync)
                {
                    throw new GameException(StringUtility.Format(
                        "Service '{0}' implements IServiceInitializableAsync and cannot be registered after world initialization (async init cannot be awaited). Register it before Initialize.",
                        service.GetType().FullName));
                }

                // 上下文先于 OnInit 注入：运行时注册与两阶段路径一致，后端 OnInit 可经 Context 解析依赖
                (service as IServiceContextAware)?.SetContext(this);
                targetScope.RegisterRuntime(contractType, service, deferMode);
                return service;
            }

            // 两阶段第一阶段：仅入图——依赖校验推迟到 Initialize（拓扑排序时统一 fail-fast）
            // 先入作用域注册表（可能抛），成功后再挂起跟踪——避免半注册状态
            targetScope.RegisterDeferred(contractType, service, deferMode);
            (service as IServiceContextAware)?.SetContext(this);
            TrackPending(contractType, service);
            return service;
        }

        /// <summary>
        /// 运行时注销并关闭指定作用域中的单个服务。
        /// </summary>
        /// <remarks>
        /// 触发 <c>OnShutdown</c> 并从注册表移除；注销后可重新以同契约注册全新实例。 <br />
        /// 初始化进行中（<see cref="IsInitializing"/>）禁止：挂起图正被按索引推进的循环消费， <br />
        /// 中途摘除会让被注销的服务仍被 <c>OnInit</c>（不记激活序 → 无 <c>OnShutdown</c>）并让其后服务的索引位移而被跳过（fail-fast）。
        /// </remarks>
        public bool Unregister(
            EServiceScopeKind scope,
            Type contractType,
            EDeferMode deferMode = EDeferMode.Defer)
        {
            if (contractType == null) throw new ArgumentNullException(nameof(contractType));
            EnsureNotInitializing("unregister a service");
            if (!TryGetScope(scope, out var targetScope)) return false;

            // 待初始化服务被注销：从挂起图移除（不驱动任何生命周期）
            if (!_initialized && UntrackPending(contractType))
                return targetScope.UnregisterDeferred(contractType, deferMode);

            return targetScope.UnregisterRuntime(contractType, deferMode);
        }

        /// <summary>
        /// 条件注销：契约当前绑定的就是 <paramref name="handler"/> 时注销并关闭它，否则空操作。
        /// </summary>
        /// <remarks>
        /// ProviderHandlerHost 生成 setter 的旧实例收尾路径：换后端时旧实例若仍是该契约的容器绑定则走容器销毁， <br />
        /// 槽位换入/测试换入的未注册实例不误伤契约上可能存在的其它绑定。
        /// </remarks>
        /// <param name="contractType">契约类型。</param>
        /// <param name="handler">待注销的处理器实例。</param>
        /// <returns>执行了注销为真。</returns>
        internal bool UnregisterIfBound(Type contractType, IService handler)
        {
            if (contractType == null || handler == null || _disposed) return false;
            if (!TryGetScope(handler.Scope, out var scope)) return false;
            if (!scope.TryGet(contractType, out var existing) || !ReferenceEquals(existing, handler)) return false;

            return Unregister(handler.Scope, contractType);
        }

        /// <summary>
        /// 运行时注销并关闭指定作用域中的单个服务（泛型版本）。
        /// </summary>
        public bool Unregister<T>(
            EServiceScopeKind scope,
            EDeferMode deferMode = EDeferMode.Defer) where T : class, IService
        {
            return Unregister(scope, typeof(T), deferMode);
        }

        private void ApplyDuplicateContractPolicy(
            EServiceScopeKind scope,
            Type contractType,
            IService existing)
        {
            switch (_duplicateContractPolicy)
            {
                case EDuplicateContractPolicy.Throw:
                    throw new GameException(StringUtility.Format(
                        "Duplicate contract registration rejected: contract '{0}' is already bound to '{1}' in {2} scope.",
                        contractType.FullName, existing.GetType().FullName, scope));

                case EDuplicateContractPolicy.Warn:
                    LogUtility.Warning(
                        "Duplicate contract registration discarded: contract '{0}' is already bound to '{1}' in {2} scope; the new instance will be ignored.",
                        contractType.FullName, existing.GetType().FullName, scope);
                    break;

                default:
                    break;
            }
        }

        /// <summary>
        /// 运行时注册路径的依赖校验：全部声明依赖必须已初始化就绪（fail-fast）。
        /// </summary>
        private void ValidateDependenciesReady(Type contractType, Type implType)
        {
            Type[] dependencies = GetDeclaredDependencies(implType);
            for (int i = 0; i < dependencies.Length; i++)
            {
                if (!IsServiceReady(dependencies[i]))
                {
                    throw new GameException(StringUtility.Format(
                        "Dependency '{0}' required by '{1}' is not initialized. Runtime registration requires all dependencies ready.",
                        dependencies[i].FullName, implType.FullName));
                }
            }
        }

        /// <summary>
        /// 契约是否已初始化就绪（跨作用域解析；严格 <see cref="EServiceState.Initialized"/>）。
        /// </summary>
        /// <remarks>
        /// 持留实例（settings 资产的 <c>[SerializeReference]</c> 后端跨会话存活）带着 <see cref="EServiceState.Disposed"/> <br />
        /// 进入新世界——按「≥ Initialized」区间判定会把它当就绪、跳过依赖边，拓扑退化成注册序。
        /// </remarks>
        internal bool IsServiceReady(Type contractType)
        {
            if (!_bindingsByContract.TryGetValue(contractType.TypeHandle, out var bindings))
                return false;
            return bindings.TryGetBest(out IService service) && GameServices.IsReady(service);
        }

        /// <summary>
        /// 读取类型的 <see cref="ServiceDependencyAttribute"/> 声明（带实例级缓存）。
        /// </summary>
        internal Type[] GetDeclaredDependencies(Type serviceType)
        {
            if (_dependencyCache.TryGetValue(serviceType, out Type[] cached))
                return cached;

            object[] attrs = serviceType.GetCustomAttributes(typeof(ServiceDependencyAttribute), false);
            if (attrs.Length == 0)
            {
                _dependencyCache[serviceType] = Array.Empty<Type>();
                return Array.Empty<Type>();
            }

            int total = 0;
            for (int i = 0; i < attrs.Length; i++)
                total += ((ServiceDependencyAttribute)attrs[i]).DependencyTypes.Length;

            var deps = new Type[total];
            int offset = 0;
            for (int i = 0; i < attrs.Length; i++)
            {
                Type[] types = ((ServiceDependencyAttribute)attrs[i]).DependencyTypes;
                Array.Copy(types, 0, deps, offset, types.Length);
                offset += types.Length;
            }

            _dependencyCache[serviceType] = deps;
            return deps;
        }

        #endregion

        #region 待初始化跟踪 [PENDING INIT TRACKING]

        // _pendingInit：注册顺序的唯一服务列表（Kahn 稳定序的依据）
        // _pendingContracts：全部待初始化契约 → 服务（含多契约绑定；Initialize 时构建拓扑索引）

        private void TrackPending(Type contractType, IService service)
        {
            _pendingContracts[contractType] = service;
            for (int i = 0; i < _pendingInit.Count; i++)
            {
                if (ReferenceEquals(_pendingInit[i], service)) return;
            }
            _pendingInit.Add(service);
        }

        /// <summary>
        /// 附加契约挂到已挂起服务（多契约绑定路径）。
        /// </summary>
        internal void TrackPendingContract(Type contractType, IService service)
        {
            _pendingContracts[contractType] = service;
        }

        /// <summary>
        /// 从挂起图移除指定契约所属的服务，返回该服务是否处于待初始化状态。
        /// </summary>
        /// <remarks>
        /// 摘除粒度是<b>服务</b>而非契约——与运行时注销路径同语义（<c>ServiceScope.UnregisterDeferred</c> 按条目一次性摘掉该实例的全部契约句柄）； <br />
        /// 只摘单契约会让实例残留在 <c>_pendingInit</c> 中而被再次 OnInit。
        /// </remarks>
        private bool UntrackPending(Type contractType)
        {
            if (!_pendingContracts.Remove(contractType, out IService service)) return false;

            _pendingContractScratch.Clear();
            foreach (var pair in _pendingContracts)
            {
                if (ReferenceEquals(pair.Value, service)) _pendingContractScratch.Add(pair.Key);
            }
            for (int i = 0; i < _pendingContractScratch.Count; i++)
                _pendingContracts.Remove(_pendingContractScratch[i]);
            _pendingContractScratch.Clear();

            for (int i = 0; i < _pendingInit.Count; i++)
            {
                if (ReferenceEquals(_pendingInit[i], service))
                {
                    _pendingInit.RemoveAt(i);
                    break;
                }
            }
            return true;
        }

        #endregion

        #region 初始化 [INITIALIZATION]

        /// <summary>
        /// 初始化世界（两阶段第二阶段）：按依赖图拓扑排序统一驱动全部挂起服务的 <c>OnInit</c>。
        /// </summary>
        /// <remarks>
        /// 顺序契约：作用域固定 App → Scene → Gameplay 逐段处理；段内按 <c>[ServiceDependency]</c> 拓扑序——初始化顺序完全由声明决定，与注册顺序无关。 <br />
        /// 缺失依赖与循环依赖在此 fail-fast；挂起服务中含 <see cref="IServiceInitializableAsync"/> 实现时抛 <see cref="GameException"/>， <br />
        /// 须改用 <see cref="InitializeAsync"/>。
        /// </remarks>
        public void Initialize()
        {
            if (_initialized || _disposed || _initializing) return;

            SortPending();

            for (int i = 0; i < _pendingInit.Count; i++)
            {
                var service = _pendingInit[i];
                if (service is IServiceInitializableAsync)
                {
                    throw new GameException(StringUtility.Format(
                        "Service '{0}' implements IServiceInitializableAsync. Use InitializeAsync instead of Initialize.",
                        service.GetType().FullName));
                }
            }

            // 重入守卫：OnInit 内的新注册追加到 _pendingInit 尾部，由本循环按索引持续推进接管
            _initializing = true;
            try
            {
                for (int i = 0; i < _pendingInit.Count; i++)
                    InitializeService(_pendingInit[i]);
            }
            finally
            {
                _initializing = false;
            }

            CompleteInitialization();
        }

        /// <summary>
        /// 异步初始化世界：拓扑序位置处逐个等待 <see cref="IServiceInitializableAsync.OnInitAsync"/>。
        /// </summary>
        public async UniTask InitializeAsync()
        {
            if (_initialized || _disposed || _initializing) return;

            SortPending();

            _initializing = true;
            try
            {
                for (int i = 0; i < _pendingInit.Count; i++)
                {
                    var service = _pendingInit[i];
                    if (service is IServiceInitializableAsync asyncInit)
                        await asyncInit.OnInitAsync();
                    InitializeService(service);
                }
            }
            finally
            {
                _initializing = false;
            }

            CompleteInitialization();
        }

        /// <summary>
        /// 拓扑排序挂起图（作用域分段 App→Scene→Gameplay，段内 Kahn）。
        /// </summary>
        private void SortPending()
        {
            if (_pendingInit.Count == 0) return;

            // 契约 → _pendingInit 索引（拓扑边解析）
            var pendingIndexByContract = new Dictionary<Type, int>(_pendingContracts.Count);
            for (int i = 0; i < _pendingInit.Count; i++)
            {
                var svc = _pendingInit[i];
                foreach (var pair in _pendingContracts)
                {
                    if (ReferenceEquals(pair.Value, svc) && !pendingIndexByContract.ContainsKey(pair.Key))
                        pendingIndexByContract[pair.Key] = i;
                }
            }

            TopologySorter.Sort(_pendingInit, pendingIndexByContract, GetDeclaredDependencies, IsServiceReady);
        }

        /// <summary>
        /// 初始化单个挂起服务：委托其作用域补齐轮询列表并驱动 OnInit（生命周期唯一路径在 scope）。
        /// </summary>
        private void InitializeService(IService service)
        {
            if (TryGetScope(service.Scope, out var scope))
                scope.ActivateService(service);
        }

        /// <summary>
        /// 初始化期图变更拦截：初始化进行中调用即抛 <see cref="GameException"/>（注销 / 关闭作用域共用）。
        /// </summary>
        /// <remarks>
        /// 挂起图正被按索引推进的循环消费，中途摘除会让被注销的服务因局部引用仍被 <c>OnInit</c>（不记激活序 → <c>OnShutdown</c> 丢失）并让其后服务的索引位移而被跳过。
        /// </remarks>
        private void EnsureNotInitializing(string action)
        {
            if (!_initializing) return;

            throw new GameException(StringUtility.Format(
                "Cannot {0} while the world is initializing. Do it after Initialize/InitializeAsync completes.",
                action));
        }

        private void CompleteInitialization()
        {
            _pendingInit.Clear();
            _pendingContracts.Clear();
            // 初始化途中被 Dispose（如 OnInitAsync 等待期间退出应用）：保持已销毁态，不再宣告已初始化
            if (!_disposed) _initialized = true;
        }

        #endregion

        #region 查找 [LOOKUP]

        /// <summary>
        /// 获取服务（未找到抛 <see cref="GameException"/>）。按 Gameplay &gt; Scene &gt; App 优先级返回最优服务。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T GetRequiredService<T>() where T : class
        {
            if (TryGet(out T service)) return service;
            throw new GameException(StringUtility.Format(
                "Service '{0}' was not found in any active scope.", typeof(T).FullName));
        }

        /// <summary>
        /// 获取服务（未找到返回 null）。按 Gameplay &gt; Scene &gt; App 优先级返回最优服务。
        /// </summary>
        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T GetService<T>() where T : class
        {
            return TryGet(out T service) ? service : null;
        }

        /// <summary>
        /// 尝试获取服务。按 Gameplay &gt; Scene &gt; App 优先级返回最优服务。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetService<T>(out T service) where T : class
        {
            return TryGet(out service);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool TryGet<T>(out T service) where T : class
        {
            if (_bindingsByContract.TryGetValue(typeof(T).TypeHandle, out var bindings) &&
                bindings.TryGetBest(out var raw))
            {
                service = raw as T;
                return service != null;
            }

            service = null;
            return false;
        }

        /// <summary>
        /// App-only 解析：只查 App 作用域，不看 Gameplay/Scene 覆盖。
        /// </summary>
        /// <remarks>
        /// 静态门面的缓存绑定语义：Gameplay/Scene 里的同名契约不得劫持 App 级门面。 <br />
        /// 不按世界初始化状态设闸——是否判红由门面冷路径与 <see cref="GameServices.GetAppService{T}"/> 各自把守。
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool TryGetApp<T>(out T service) where T : class
        {
            if (TryGetScope(EServiceScopeKind.App, out var scope) &&
                scope.TryGet(typeof(T), out var raw))
            {
                service = raw as T;
                return service != null;
            }

            service = null;
            return false;
        }

        /// <summary>
        /// App-only 解析（非泛型版）：测试接缝读旧绑定用（<c>GameServices.SetAppServiceForTests</c>）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool TryGetApp(Type contractType, out IService service)
        {
            if (TryGetScope(EServiceScopeKind.App, out var scope) &&
                scope.TryGet(contractType, out var raw))
            {
                service = raw;
                return service != null;
            }

            service = null;
            return false;
        }

        #endregion

        #region 契约绑定管理 [BINDING MANAGEMENT]

        // 由 ServiceScope 在注册/附加契约/注销时调用——跨作用域视图的唯一写入点

        internal void AddBinding(ServiceScope scope, RuntimeTypeHandle handle, IService service)
        {
            _bindingsByContract.TryGetValue(handle, out var bindings);
            bool changed = !ReferenceEquals(bindings.Get(scope.Kind), service);
            bindings.Set(scope.Kind, service);
            _bindingsByContract[handle] = bindings;

            // 关停期不逐条递增：整个世界的绑定即将作废，逐条递增只是噪声；Dispose 收尾统一递增一次即可让门面缓存失效
            if (changed && scope.Kind == EServiceScopeKind.App && !_shuttingDown)
            {
                AppBindingVersion++;
            }
        }

        internal void RemoveBinding(ServiceScope scope, RuntimeTypeHandle handle, IService service)
        {
            if (!_bindingsByContract.TryGetValue(handle, out var bindings)) return;

            bool changed = ReferenceEquals(bindings.Get(scope.Kind), service);
            bindings.Clear(scope.Kind, service);
            if (bindings.IsEmpty)
                _bindingsByContract.Remove(handle);
            else
                _bindingsByContract[handle] = bindings;

            // 关停期不逐条递增：整个世界的绑定即将作废，逐条递增只是噪声；Dispose 收尾统一递增一次即可让门面缓存失效
            if (changed && scope.Kind == EServiceScopeKind.App && !_shuttingDown)
            {
                AppBindingVersion++;
            }
        }

        #endregion

        #region 轮询驱动 [TICK DRIVERS]

        // 固定作用域序 App→Scene→Gameplay（3 槽恒定，零排序）；拦截器在作用域帧边界通知一次。

        /// <summary>
        /// 每帧 Update 轮询驱动。
        /// </summary>
        public void Tick(float elapseSeconds, float realElapseSeconds)
        {
            bool notify = HasInterceptors;
            for (int i = 0; i < s_ScopeCount; i++)
            {
                var scope = _scopes[i];
                if (scope == null || scope.IsDisposed) continue;

                if (notify)
                    InvokeBeforeScopeTick(scope.Kind, elapseSeconds, realElapseSeconds);

                scope.Tick(elapseSeconds, realElapseSeconds);

                if (notify)
                    InvokeAfterScopeTick(scope.Kind, elapseSeconds, realElapseSeconds);
            }
        }

        /// <summary>
        /// 每帧 FixedUpdate 轮询驱动。
        /// </summary>
        public void FixedTick(float elapseSeconds, float realElapseSeconds)
        {
            for (int i = 0; i < s_ScopeCount; i++)
            {
                var scope = _scopes[i];
                if (scope == null || scope.IsDisposed) continue;
                scope.FixedTick(elapseSeconds, realElapseSeconds);
            }
        }

        /// <summary>
        /// 每帧 LateUpdate 轮询驱动。
        /// </summary>
        public void LateTick(float elapseSeconds, float realElapseSeconds)
        {
            for (int i = 0; i < s_ScopeCount; i++)
            {
                var scope = _scopes[i];
                if (scope == null || scope.IsDisposed) continue;
                scope.LateTick(elapseSeconds, realElapseSeconds);
            }
        }

        /// <summary>
        /// 编辑器 Gizmos 绘制驱动。
        /// </summary>
        public void DrawGizmos()
        {
            for (int i = 0; i < s_ScopeCount; i++)
            {
                var scope = _scopes[i];
                if (scope == null || scope.IsDisposed) continue;
                scope.DrawGizmos();
            }
        }

        #endregion

        #region 关闭 [SHUTDOWN]

        /// <summary>
        /// 登记一枚作用域退订动作（<see cref="EventBus"/>.SubscribeScoped 的台账；世界销毁只清理本世界登记，实例级化）。
        /// </summary>
        internal void RegisterScopedUnsubscriber(EServiceScopeKind kind, Action unsubscribe)
        {
            if (!_scopedUnsubscribers.TryGetValue(kind, out var list))
            {
                list = new List<Action>(4);
                _scopedUnsubscribers.Add(kind, list);
            }

            list.Add(unsubscribe);
        }

        /// <summary>
        /// 清空指定作用域的全部登记退订动作（幂等静默；容器关停钩子，不对业务暴露）。
        /// </summary>
        private void ClearScopedUnsubscribers(EServiceScopeKind kind)
        {
            if (!_scopedUnsubscribers.TryGetValue(kind, out var list)) return;

            _scopedUnsubscribers.Remove(kind);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                list[i]();
            }
        }

        /// <summary>
        /// 关闭指定作用域。服务按逆初始化序（依赖方先）关闭。
        /// </summary>
        /// <remarks>
        /// 初始化进行中禁止（同 <see cref="Unregister"/>）：作用域销毁后其服务仍留在挂起图里，会成为幽灵拓扑节点并被重新 <c>OnInit</c>。
        /// </remarks>
        public void ShutdownScope(EServiceScopeKind kind)
        {
            EnsureNotInitializing("shut down a scope");
            if (TryGetScope(kind, out var scope))
            {
                scope.Dispose();
                _scopes[(int)kind] = null;
            }

            // 事件作用域台账最后清：关停体内的 OnShutdown 仍可发布事件，订阅清理在其之后
            ClearScopedUnsubscribers(kind);
        }

        /// <summary>
        /// 异步关闭指定作用域（按 <see cref="ShutdownBudget"/> 等待）。对实现 <see cref="IAsyncShutdownService"/> 的服务先异步关闭。
        /// </summary>
        public async UniTask ShutdownScopeAsync(EServiceScopeKind kind)
        {
            await ShutdownScopeAsync(kind, ShutdownBudget);
        }

        /// <summary>
        /// 异步关闭指定作用域（显式预算版）。对实现 <see cref="IAsyncShutdownService"/> 的服务先异步关闭。
        /// </summary>
        public async UniTask ShutdownScopeAsync(EServiceScopeKind kind, ShutdownBudget budget)
        {
            EnsureNotInitializing("shut down a scope");
            if (TryGetScope(kind, out var scope))
            {
                await scope.DisposeAsync(budget);
                if (!scope.IsDisposed)
                {
                    // 迭代中延迟销毁：手动完成
                    scope.Dispose();
                }
                _scopes[(int)kind] = null;
            }

            // 事件作用域台账最后清（同 ShutdownScope）
            ClearScopedUnsubscribers(kind);
        }

        /// <summary>
        /// 关闭全部作用域并销毁世界。逆序：Gameplay → Scene → App（依赖方先于被依赖方释放）。
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _shuttingDown = true;
            for (int i = s_ScopeCount - 1; i >= 0; i--)
            {
                _scopes[i]?.Dispose();
                _scopes[i] = null;
                ClearScopedUnsubscribers((EServiceScopeKind)i);
            }

            _bindingsByContract.Clear();
            _pendingInit.Clear();
            _pendingContracts.Clear();
            _interceptors.Clear();
            _dependencyCache.Clear();
            _initialized = false;
            // 版本递增：门面读面（AppServiceCache）按版本判失效，绕过 GameServices.Shutdown 直接 Dispose
            // 默认世界时也必须让缓存看到绑定已变，否则会继续投影已关停的后端。
            AppBindingVersion++;
            _disposed = true;
        }

        /// <summary>
        /// 异步关闭全部作用域并销毁世界（按 <see cref="ShutdownBudget"/> 等待）。逆序：Gameplay → Scene → App。
        /// </summary>
        public async UniTask DisposeAsync()
        {
            await DisposeAsync(ShutdownBudget);
        }

        /// <summary>
        /// 异步关闭全部作用域并销毁世界（显式预算版）。逆序：Gameplay → Scene → App。
        /// </summary>
        public async UniTask DisposeAsync(ShutdownBudget budget)
        {
            if (_disposed) return;

            _shuttingDown = true;
            for (int i = s_ScopeCount - 1; i >= 0; i--)
            {
                if (TryGetScope((EServiceScopeKind)i, out var scope))
                {
                    await scope.DisposeAsync(budget);
                    if (!scope.IsDisposed) scope.Dispose();
                    _scopes[i] = null;
                }

                ClearScopedUnsubscribers((EServiceScopeKind)i);
            }

            _bindingsByContract.Clear();
            _pendingInit.Clear();
            _pendingContracts.Clear();
            _interceptors.Clear();
            _dependencyCache.Clear();
            _initialized = false;
            AppBindingVersion++;
            _disposed = true;
        }

        #endregion

        #region 诊断 [DIAGNOSTICS]

        internal void CollectDiagnosticInfo(List<GameServices.DiagnosticInfo> buffer)
        {
            for (int i = 0; i < s_ScopeCount; i++)
                _scopes[i]?.CollectDiagnosticInfo(buffer);
        }

        /// <summary>
        /// 清零全部作用域的轮询耗时统计。
        /// </summary>
        public void ResetPollStatistics()
        {
            for (int i = 0; i < s_ScopeCount; i++)
                _scopes[i]?.ResetPollStatistics();
        }

        #endregion

        #region CrossScopeBindings 值类型 [CROSS-SCOPE BINDINGS STRUCT]

        /// <summary>
        /// 跨作用域契约绑定值类型：内联 App/Scene/Gameplay 三个引用槽（null 即空槽）。
        /// </summary>
        /// <remarks>
        /// <see cref="TryGetBest"/> 按 Gameplay &gt; Scene &gt; App 优先级返回最优服务。
        /// </remarks>
        private struct CrossScopeBindings
        {
            private IService _app;
            private IService _scene;
            private IService _gameplay;

            public bool IsEmpty => _app == null && _scene == null && _gameplay == null;

            /// <summary>
            /// 读取指定作用域槽位的当前绑定（无绑定返回 null；AppBindingVersion 变更判据用）。
            /// </summary>
            public IService Get(EServiceScopeKind kind)
            {
                switch (kind)
                {
                    case EServiceScopeKind.App: return _app;
                    case EServiceScopeKind.Scene: return _scene;
                    case EServiceScopeKind.Gameplay: return _gameplay;
                    default: return null;
                }
            }

            public void Set(EServiceScopeKind kind, IService service)
            {
                switch (kind)
                {
                    case EServiceScopeKind.App: _app = service; break;
                    case EServiceScopeKind.Scene: _scene = service; break;
                    case EServiceScopeKind.Gameplay: _gameplay = service; break;
                }
            }

            public void Clear(EServiceScopeKind kind, IService service)
            {
                switch (kind)
                {
                    case EServiceScopeKind.App:
                        if (ReferenceEquals(_app, service)) _app = null;
                        break;
                    case EServiceScopeKind.Scene:
                        if (ReferenceEquals(_scene, service)) _scene = null;
                        break;
                    case EServiceScopeKind.Gameplay:
                        if (ReferenceEquals(_gameplay, service)) _gameplay = null;
                        break;
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool TryGetBest(out IService service)
            {
                if (_gameplay != null) { service = _gameplay; return true; }
                if (_scene != null) { service = _scene; return true; }
                if (_app != null) { service = _app; return true; }
                service = null;
                return false;
            }
        }

        #endregion
    }
}
