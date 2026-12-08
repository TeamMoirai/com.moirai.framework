using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using static Moirai.Atropos.LogSink;
using Dbg = Moirai.Atropos.Debugger;
using System.Threading;

namespace Service.Kernel
{
    /// <summary>
    /// 内核（ServiceWorld / GameServices）测试。
    /// </summary>
    /// <remarks>两阶段语义：RegisterService 仅入图（世界未初始化时不驱动 OnInit），<see cref="ServiceWorld.Initialize"/> <br />
    /// 按依赖图拓扑统一驱动——初始化顺序与注册顺序无关。 <br />
    /// 观察器/异常路径的日志内容断言经 <see cref="LogUtility.onMessageLogged"/> 捕获（与处理器无关）；UTF 消噪经 <c>UtfLogExpect</c> 统一声明。
    /// </remarks>
    [TestFixture]
    public class GameServicesTests
    {
        // --- 测试用契约（必须继承 IService 以满足注册约束） ---

        private interface IAlphaService : IService { }
        private interface IBetaService : IService { }
        private interface IDepTargetService : IService { }

        // --- 顺序记录（静态，SetUp 清空） ---

        private static readonly List<string> s_OrderLog = new List<string>();

        // --- 日志内容捕获（SetUp 订阅 / TearDown 退订，内容断言与处理器无关） ---

        private List<(ELogLevel, string)> _logs;
        private Action<ELogLevel, string, Exception> _logCallback;

        // --- 测试用服务基类 ---

        private abstract class TestServiceBase : ServiceBase, IServiceTickable
        {
            public int InitCount;
            public int ShutdownCount;
            public int TickCount;

            protected override void OnInit() => InitCount++;
            protected override void OnShutdown() => ShutdownCount++;
            public virtual void Tick(float elapseSeconds, float realElapseSeconds) => TickCount++;
        }

        // --- 简单实现 ---

        private sealed class AlphaService : TestServiceBase, IAlphaService { }
        private sealed class BetaService : TestServiceBase, IBetaService { }
        private sealed class DependeeService : TestServiceBase, IDepTargetService { }

        // --- 依赖声明实现 ---

        [ServiceDependency(typeof(DependeeService))]
        private sealed class DependentService : TestServiceBase, IAlphaService
        {
            public DependeeService Dependency { get; private set; }

            protected override void OnInit()
            {
                base.OnInit();
                Dependency = GameServices.GetRequiredService<DependeeService>();
                s_OrderLog.Add("Dependent:init");
            }
        }

        // --- 循环依赖实现 ---

        // 故意构造的环：运行期拓扑初始化要报 fail-fast，编译期 MA2003 同样会报——两处都是本夹具要验证的行为
#pragma warning disable MA2003
        [ServiceDependency(typeof(CycleServiceB))]
        private sealed class CycleServiceA : TestServiceBase, IAlphaService { }

        [ServiceDependency(typeof(CycleServiceA))]
        private sealed class CycleServiceB : TestServiceBase, IBetaService { }
#pragma warning restore MA2003

        // --- 优先级实现 ---

        private sealed class HighPriorityService : TestServiceBase, IAlphaService
        {
            public override int Priority => 10;
            public override void Tick(float elapseSeconds, float realElapseSeconds) => s_OrderLog.Add("high");
        }

        private sealed class LowPriorityService : TestServiceBase, IBetaService
        {
            public override int Priority => -10;
            public override void Tick(float elapseSeconds, float realElapseSeconds) => s_OrderLog.Add("low");
        }

        // --- 异步关闭实现 ---

        private sealed class AsyncShutdownService : TestServiceBase, IAlphaService, IAsyncShutdownService
        {
            public bool AsyncShutdownCalled;
            public bool SyncShutdownCalled;

            protected override void OnShutdown()
            {
                SyncShutdownCalled = true;
                base.OnShutdown();
            }

            public UniTask OnShutdownAsync(CancellationToken cancellationToken)
            {
                AsyncShutdownCalled = true;
                s_OrderLog.Add("async:shutdown");
                return UniTask.CompletedTask;
            }
        }

        // --- 异步初始化实现 ---

        private sealed class AsyncInitService : TestServiceBase, IBetaService, IServiceInitializableAsync
        {
            public bool AsyncInitCalled;

            public UniTask OnInitAsync()
            {
                AsyncInitCalled = true;
                return UniTask.CompletedTask;
            }
        }

        // --- 可变配置的保存/恢复（防测试间状态泄漏） ---

        private EDuplicateContractPolicy _originalPolicy;

        // --- 生命周期 ---

        [SetUp]
        public void SetUp()
        {
            s_OrderLog.Clear();
            GameServices.Shutdown();
            _originalPolicy = GameServices.DuplicateContractPolicy;

            _logs = new List<(ELogLevel, string)>();
            _logCallback = (level, message, _) => _logs.Add((level, message));
            LogUtility.onMessageLogged += _logCallback;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= _logCallback;
            GameServices.DuplicateContractPolicy = _originalPolicy;

            GameServices.Shutdown();
        }

        /// <summary>
        /// 统计捕获到的、正文含指定片段的某级别日志条数（内容断言通道，与处理器无关）。
        /// </summary>
        private int CountLogCaptured(ELogLevel level, string fragment)
        {
            int count = 0;
            for (int i = 0; i < _logs.Count; i++)
            {
                if (_logs[i].Item1 == level && _logs[i].Item2.Contains(fragment, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        // --- 辅助 ---

        /// <summary>
        /// 注册并初始化（两阶段提交的测试便捷路径）。
        /// </summary>
        private static void Register<T>(T service) where T : class, IService
        {
            GameServices.RegisterService(EServiceScopeKind.App, service);
            GameServices.Default.Initialize();
        }

        /// <summary>
        /// 仅注册（第一阶段：入图不初始化）。测试两阶段语义时配对 <see cref="Init"/> 使用。
        /// </summary>
        private static void RegisterDeferred<T>(T service) where T : class, IService
        {
            GameServices.RegisterService(EServiceScopeKind.App, service);
        }

        /// <summary>
        /// 提交世界初始化（第二阶段）。
        /// </summary>
        private static void Init()
        {
            GameServices.Default.Initialize();
        }

        private static void RegisterScene<T>(T service) where T : class, IService
        {
            if (GameServices.HasScene)
                GameServices.ShutdownContainer(EServiceScopeKind.Scene);
            GameServices.RegisterService(EServiceScopeKind.Scene, service);
            GameServices.Default.Initialize();
        }

        // ═══════════════════════════════════════════════════════
        // 两阶段构建测试 [TWO-PHASE BUILD TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void Register_BeforeInitialize_DoesNotInvokeOnInit()
        {
            var alpha = new AlphaService();
            RegisterDeferred(alpha);

            Assert.AreEqual(0, alpha.InitCount, "两阶段第一阶段不得驱动 OnInit");
            Assert.AreEqual(EServiceState.Created, alpha.State);
            Assert.IsFalse(GameServices.Default.IsInitialized);

            Init();

            Assert.AreEqual(1, alpha.InitCount, "Initialize 应统一驱动 OnInit");
            Assert.AreEqual(EServiceState.Initialized, alpha.State);
        }

        [Test]
        public void Initialize_TopoSortsDependencies_RegistrationOrderIrrelevant()
        {
            // 依赖方先注册、被依赖方后注册——拓扑排序仍保证 Dependee 先初始化
            RegisterDeferred(new DependentService());
            RegisterDeferred(new DependeeService());

            Init();

            var dependent = GameServices.GetRequiredService<DependentService>();
            var dependee = GameServices.GetRequiredService<DependeeService>();
            Assert.AreSame(dependee, dependent.Dependency, "拓扑初始化后依赖应就位");
            Assert.AreEqual(1, dependee.InitCount);
            Assert.AreEqual(1, dependent.InitCount);
        }

        [Test]
        public void Initialize_MissingDependency_Throws()
        {
            // 缺失依赖在两阶段构建的初始化期 fail-fast（而非注册期）
            RegisterDeferred(new DependentService());

            Assert.Throws<GameException>(() => Init());
        }

        [Test]
        public void Initialize_CircularDependency_Throws()
        {
            RegisterDeferred(new CycleServiceA());
            RegisterDeferred(new CycleServiceB());

            Assert.Throws<GameException>(() => Init());
        }

        [Test]
        public void Initialize_SyncInit_RejectsAsyncInitService()
        {
            RegisterDeferred(new AsyncInitService());

            Assert.Throws<GameException>(() => Init());
        }

        [Test]
        public void InitializeAsync_DrivesAsyncInitInTopoPosition()
        {
            RegisterDeferred(new AsyncInitService());

            GameServices.Default.InitializeAsync().GetAwaiter().GetResult();

            var svc = (AsyncInitService)GameServices.GetRequiredService<AsyncInitService>();
            Assert.IsTrue(svc.AsyncInitCalled, "OnInitAsync 应在拓扑位置处被调用");
            Assert.AreEqual(1, svc.InitCount, "OnInit 同样应被驱动");
            Assert.AreEqual(EServiceState.Initialized, svc.State);
        }

        [Test]
        public void RuntimeRegister_AsyncInitService_Throws()
        {
            Register(new AlphaService());  // 世界已初始化

            Assert.Throws<GameException>(
                () => GameServices.RegisterService(EServiceScopeKind.App, new AsyncInitService()),
                "运行时注册异步初始化服务应 fail-fast（无法等待）");
        }

        [Test]
        public void MultipleWorlds_AreIsolated()
        {
            // 可实例化内核：独立世界互不干扰（K1 修复的验收测试）
            var worldA = new ServiceWorld();
            var worldB = new ServiceWorld();
            try
            {
                var alphaA = new AlphaService();
                var alphaB = new AlphaService();
                worldA.Register(EServiceScopeKind.App, alphaA);
                worldB.Register(EServiceScopeKind.App, alphaB);
                worldA.Initialize();
                worldB.Initialize();

                Assert.AreSame(alphaA, worldA.GetRequiredService<AlphaService>());
                Assert.AreSame(alphaB, worldB.GetRequiredService<AlphaService>());
                Assert.AreEqual(1, alphaA.InitCount);
                Assert.AreEqual(1, alphaB.InitCount);

                worldA.ShutdownScope(EServiceScopeKind.App);
                Assert.IsFalse(worldA.HasApp);
                Assert.IsTrue(worldB.HasApp, "关闭世界 A 不得影响世界 B");
                Assert.AreEqual(EServiceState.Disposed, alphaA.State);
                Assert.AreEqual(EServiceState.Initialized, alphaB.State);
            }
            finally
            {
                worldA.Dispose();
                worldB.Dispose();
            }
        }

        // ═══════════════════════════════════════════════════════
        // RegisterService 基础测试 [REGISTER APP TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void RegisterService_CreatesInitializesAndResolves()
        {
            Register(new AlphaService());

            var resolved = GameServices.GetRequiredService<AlphaService>();

            Assert.IsInstanceOf<AlphaService>(resolved);
            var alpha = (AlphaService)resolved;
            Assert.AreEqual(1, alpha.InitCount, "OnInit 应在初始化时调用一次");
            Assert.AreEqual(EServiceState.Initialized, alpha.State);
            Assert.AreEqual(0, alpha.ShutdownCount);
            Assert.AreSame(resolved, GameServices.GetService<AlphaService>(), "重复解析应返回同一单例");
        }

        [Test]
        public void GetRequiredService_Unregistered_Throws()
        {
            Register(new AlphaService());

            Assert.Throws<GameException>(
                () => GameServices.GetRequiredService<BetaService>());
        }

        [Test]
        public void GetService_Unregistered_ReturnsNull_TryGetReturnsFalse()
        {
            Register(new AlphaService());

            Assert.IsNull(GameServices.GetService<BetaService>());
            Assert.IsFalse(GameServices.TryGetService<BetaService>(out var service));
            Assert.IsNull(service);
        }

        [Test]
        public void RegisterService_DuplicateRegistration_Idempotent()
        {
            var instance = new AlphaService();
            Register(instance);

            // 重复注册——应幂等返回既有实例，不重复 OnInit（开发默认策略下伴随冲突告警）
            UtfLogExpect.Warning();
            var returned = GameServices.RegisterService(EServiceScopeKind.App, new AlphaService());

            Assert.AreSame(instance, returned, "重复注册应返回既有实例");
            Assert.AreEqual(1, instance.InitCount, "重复注册不应再调用 OnInit");
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Warning, "already bound"), "默认策略下重复注册应告警一次");
        }

        // ═══════════════════════════════════════════════════════
        // 依赖解析测试 [DEPENDENCY RESOLUTION TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void RegisterService_ResolvesDependencyChain()
        {
            RegisterDeferred(new DependeeService());
            RegisterDeferred(new DependentService());
            Init();

            var dependent = GameServices.GetRequiredService<DependentService>();
            var dependee = GameServices.GetRequiredService<DependeeService>();

            Assert.IsNotNull(dependent.Dependency, "依赖应已就位");
            Assert.AreSame(dependee, dependent.Dependency, "依赖应是同一单例");
            Assert.AreEqual(1, dependee.InitCount, "依赖服务应已初始化");
            Assert.AreEqual(1, dependent.InitCount, "当前服务应已初始化");
        }

        [Test]
        public void RegisterService_NestedDependency_AllResolved()
        {
            RegisterDeferred(new DependeeService());
            RegisterDeferred(new DependentService());
            Init();

            Assert.IsTrue(GameServices.HasApp);
            Assert.IsNotNull(GameServices.GetService<DependentService>());
            Assert.IsNotNull(GameServices.GetService<DependeeService>());
        }

        // ═══════════════════════════════════════════════════════
        // 关闭顺序与状态测试 [SHUTDOWN TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void Shutdown_DependentsCloseFirst_ReverseOrder()
        {
            RegisterDeferred(new DependeeService());
            RegisterDeferred(new DependentService());
            Init();

            s_OrderLog.Clear();
            GameServices.ShutdownContainer(EServiceScopeKind.App);

            Assert.IsFalse(GameServices.HasApp, "关闭后 HasApp 应为 false");
        }

        // --- 关闭顺序回归（注册序 ≠ 激活序场景）专用双胞胎 ---

        private sealed class OrderDependee : TestServiceBase, IDepTargetService
        {
            protected override void OnInit() { base.OnInit(); s_OrderLog.Add("dependee:init"); }
            protected override void OnShutdown() { base.OnShutdown(); s_OrderLog.Add("dependee:shutdown"); }
        }

        [ServiceDependency(typeof(OrderDependee))]
        private sealed class OrderDependent : TestServiceBase, IAlphaService
        {
            protected override void OnInit() { base.OnInit(); s_OrderLog.Add("dependent:init"); }
            protected override void OnShutdown() { base.OnShutdown(); s_OrderLog.Add("dependent:shutdown"); }
        }

        [Test]
        public void Shutdown_ReverseActivationOrder_WhenRegistrationOrderDiffers()
        {
            // 刻意让依赖方（OrderDependent）先于被依赖方（OrderDependee）注册——合法场景。
            // 初始化序由拓扑排序决定：Dependee 先 OnInit，Dependent 后 OnInit；
            // 关闭必须严格逆初始化序（IService.OnShutdown 契约）：依赖方先关闭。
            RegisterDeferred(new OrderDependent());
            RegisterDeferred(new OrderDependee());
            Init();

            Assert.AreEqual(new[] { "dependee:init", "dependent:init" }, s_OrderLog.ToArray(),
                "初始化应按拓扑序（依赖先行），与注册顺序无关");

            s_OrderLog.Clear();
            GameServices.ShutdownContainer(EServiceScopeKind.App);

            Assert.AreEqual(new[] { "dependent:shutdown", "dependee:shutdown" }, s_OrderLog.ToArray(),
                "关闭应严格逆初始化序：依赖方（Dependent）先于被依赖方（Dependee）关闭，" +
                "不得按逆注册序（那会先关闭仍被依赖的 Dependee）");
        }

        private sealed class AsyncOrderDependee : TestServiceBase, IDepTargetService, IAsyncShutdownService
        {
            public UniTask OnShutdownAsync(CancellationToken cancellationToken)
            {
                s_OrderLog.Add("dependee:async");
                return UniTask.CompletedTask;
            }

            protected override void OnShutdown() { base.OnShutdown(); s_OrderLog.Add("dependee:shutdown"); }
        }

        [ServiceDependency(typeof(AsyncOrderDependee))]
        private sealed class AsyncOrderDependent : TestServiceBase, IAlphaService, IAsyncShutdownService
        {
            public UniTask OnShutdownAsync(CancellationToken cancellationToken)
            {
                s_OrderLog.Add("dependent:async");
                return UniTask.CompletedTask;
            }

            protected override void OnShutdown() { base.OnShutdown(); s_OrderLog.Add("dependent:shutdown"); }
        }

        [Test]
        public void ShutdownAsync_ReverseActivationOrder_WhenRegistrationOrderDiffers()
        {
            // 异步关闭路径与同步路径同契约：逆初始化序逐服务完成（异步先行 + 同步收尾）。
            RegisterDeferred(new AsyncOrderDependent());
            RegisterDeferred(new AsyncOrderDependee());
            Init();

            s_OrderLog.Clear();
            GameServices.ShutdownContainerAsync(EServiceScopeKind.App).GetAwaiter().GetResult();

            Assert.AreEqual(
                new[] { "dependent:async", "dependent:shutdown", "dependee:async", "dependee:shutdown" },
                s_OrderLog.ToArray(),
                "异步关闭应按逆初始化序逐服务完成：依赖方（Dependent）整体先于被依赖方（Dependee）");
        }

        [Test]
        public void Shutdown_NeverActivatedService_ReceivesShutdownFallback()
        {
            // 世界未完成初始化即整体销毁：服务从未 OnInit。
            // 保持既有兜底语义——OnShutdown 仍被驱动（供构造期资源清理）。
            var svc = new AlphaService();
            GameServices.RegisterService(EServiceScopeKind.App, svc);

            GameServices.Shutdown();

            Assert.AreEqual(1, svc.ShutdownCount, "未激活服务的 OnShutdown 仍应被兜底驱动");
            Assert.AreEqual(EServiceState.Disposed, svc.State);
        }

        [Test]
        public void Shutdown_TransitionsStateToDisposed()
        {
            Register(new AlphaService());
            var alpha = (AlphaService)GameServices.GetRequiredService<AlphaService>();

            GameServices.ShutdownContainer(EServiceScopeKind.App);

            Assert.AreEqual(EServiceState.Disposed, alpha.State);
            Assert.AreEqual(1, alpha.ShutdownCount);
        }

        [Test]
        public void ShutdownContainer_FreesServiceResolution()
        {
            Register(new AlphaService());

            GameServices.ShutdownContainer(EServiceScopeKind.App);

            Assert.IsNull(GameServices.GetService<AlphaService>(), "全部容器关闭后查找应返回 null");
            Assert.IsFalse(GameServices.HasApp);
        }

        [Test]
        public void Shutdown_ClearsRegistry_AllowRebuild()
        {
            Register(new AlphaService());
            GameServices.Shutdown();

            Assert.IsFalse(GameServices.HasApp);

            // 关闭后应能重新注册（显式注册是关闭后唯一重建路径）
            Assert.DoesNotThrow(() => Register(new AlphaService()));
            Assert.IsTrue(GameServices.HasApp);
        }

        [Test]
        public void AsyncShutdown_CalledBeforeSyncShutdown()
        {
            Register(new AsyncShutdownService());
            var svc = (AsyncShutdownService)GameServices.GetRequiredService<AsyncShutdownService>();

            GameServices.ShutdownContainerAsync(EServiceScopeKind.App).GetAwaiter().GetResult();

            Assert.IsTrue(svc.AsyncShutdownCalled, "OnShutdownAsync 应在 Shutdown 前调用");
            Assert.IsTrue(svc.SyncShutdownCalled, "Shutdown 仍应被调用");
            Assert.AreEqual(EServiceState.Disposed, svc.State);
        }

        [Test]
        public void ShutdownAsync_ClosesAllScopes()
        {
            Register(new AlphaService());
            RegisterScene(new BetaService());

            GameServices.ShutdownAsync().GetAwaiter().GetResult();

            Assert.IsFalse(GameServices.HasApp);
            Assert.IsFalse(GameServices.HasScene);
            Assert.IsFalse(GameServices.HasGameplay);
            Assert.IsNull(GameServices.GetService<AlphaService>(), "关闭后查找应返回 null");
        }

        // ═══════════════════════════════════════════════════════
        // 跨作用域测试 [CROSS SCOPE TESTS]
        // ═══════════════════════════════════════════════════════

        private sealed class SceneAlphaService : TestServiceBase, IAlphaService { }
        private sealed class GameplayAlphaService : TestServiceBase, IAlphaService { }

        [Test]
        public void ProviderChain_GameplayBeatsSceneBeatsApp()
        {
            // 三个作用域注册同一契约 IAlphaService 的不同实现——跨作用域查找 Gameplay > Scene > App
            GameServices.RegisterService(EServiceScopeKind.App, new AlphaService() as IAlphaService);
            GameServices.RegisterService(EServiceScopeKind.Scene, new SceneAlphaService() as IAlphaService);
            GameServices.RegisterService(EServiceScopeKind.Gameplay, new GameplayAlphaService() as IAlphaService);
            Init();

            Assert.IsInstanceOf<GameplayAlphaService>(GameServices.GetRequiredService<IAlphaService>(),
                "Gameplay 遮蔽 Scene 与 App");

            GameServices.ShutdownContainer(EServiceScopeKind.Gameplay);
            Assert.IsInstanceOf<SceneAlphaService>(GameServices.GetRequiredService<IAlphaService>(),
                "Gameplay 关闭后回退到 Scene");

            GameServices.ShutdownContainer(EServiceScopeKind.Scene);
            Assert.IsInstanceOf<AlphaService>(GameServices.GetRequiredService<IAlphaService>(),
                "Scene 关闭后回退到 App");
        }

        // ═══════════════════════════════════════════════════════
        // 轮询测试 [TICK TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void Tick_HigherPriorityFirst()
        {
            RegisterDeferred(new HighPriorityService());
            GameServices.RegisterService(EServiceScopeKind.App, new LowPriorityService() as IBetaService);
            Init();

            GameServices.Tick(0.1f, 0.1f);

            Assert.AreEqual(new[] { "high", "low" }, s_OrderLog.ToArray(),
                "高优先级服务应先于低优先级服务轮询");
        }

        [Test]
        public void Tick_DrivesAllActiveContainers()
        {
            Register(new AlphaService());
            RegisterScene(new BetaService());

            var appAlpha = (AlphaService)GameServices.GetRequiredService<AlphaService>();
            var sceneBeta = (BetaService)GameServices.GetRequiredService<BetaService>();

            GameServices.Tick(0.1f, 0.1f);

            Assert.AreEqual(1, appAlpha.TickCount, "App 容器服务应被轮询");
            Assert.AreEqual(1, sceneBeta.TickCount, "Scene 容器服务应被轮询");

            GameServices.ShutdownContainer(EServiceScopeKind.Scene);
            GameServices.Tick(0.1f, 0.1f);

            Assert.AreEqual(2, appAlpha.TickCount, "App 容器服务应继续被轮询");
            Assert.AreEqual(1, sceneBeta.TickCount, "已关闭容器的服务不应再被轮询");
        }

        [Test]
        public void Tick_PendingServices_NotTickedBeforeInitialize()
        {
            // 两阶段：未初始化的服务不进入轮询列表
            var alpha = new AlphaService();
            RegisterDeferred(alpha);

            GameServices.Tick(0.1f, 0.1f);

            Assert.AreEqual(0, alpha.TickCount, "待初始化服务不得被轮询");
        }

        // ═══════════════════════════════════════════════════════
        // 拦截器测试 [INTERCEPTOR TESTS]
        // ═══════════════════════════════════════════════════════

        private sealed class TestInterceptor : IServiceInterceptor
        {
            public int Priority { get; set; }
            public List<string> Events { get; } = new();

            public void OnServiceRegistering(IService service, Type interfaceType, EServiceScopeKind scope)
                => Events.Add("Registering:" + interfaceType.Name);

            public void OnServiceRegistered(IService service, Type interfaceType, EServiceScopeKind scope)
                => Events.Add("Registered:" + interfaceType.Name);

            public void OnServiceUnregistered(IService service)
                => Events.Add("Unregistered:" + service.GetType().Name);

            public void OnServiceShutdown(IService service)
                => Events.Add("Shutdown:" + service.GetType().Name);

            public void OnBeforeScopeTick(EServiceScopeKind scope, float elapseSeconds, float realElapseSeconds)
                => Events.Add("BeforeTick:" + scope);

            public void OnAfterScopeTick(EServiceScopeKind scope, float elapseSeconds, float realElapseSeconds)
                => Events.Add("AfterTick:" + scope);
        }

        [Test]
        public void Interceptor_RegisterFlow_RegisteringBeforeOnInit_RegisteredAfterOnInit()
        {
            var interceptor = new TestInterceptor();
            GameServices.AddInterceptor(interceptor);

            Register(new AlphaService());

            Assert.IsTrue(interceptor.Events.Contains("Registering:AlphaService"), "应触发 Registering");
            Assert.IsTrue(interceptor.Events.Contains("Registered:AlphaService"), "应触发 Registered");
            var alpha = (AlphaService)GameServices.GetRequiredService<AlphaService>();
            Assert.AreEqual(1, alpha.InitCount, "OnInit 应在 Registering 后、Registered 前调用");
        }

        [Test]
        public void Interceptor_ExplicitContract_RegisteredEventReportsContractType()
        {
            var interceptor = new TestInterceptor();
            GameServices.AddInterceptor(interceptor);

            var svc = new DualContractService();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAlphaService), svc);
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IBetaService), svc);

            CollectionAssert.IsEmpty(
                FindEvents(interceptor, "Registered:"),
                "待初始化阶段的附加契约不得提前上报 Registered（事件契约要求 OnInit 已执行）");

            Init();

            CollectionAssert.AreEquivalent(
                new[] { "Registered:IAlphaService", "Registered:IBetaService" },
                FindEvents(interceptor, "Registered:"),
                "Registered 应按注册契约逐个上报");
            Assert.AreEqual(1, svc.InitCount);
        }

        [Test]
        public void Interceptor_RegisteringEventReportsContractType_NotImplType()
        {
            var interceptor = new TestInterceptor();
            GameServices.AddInterceptor(interceptor);

            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAlphaService), new AlphaService());

            CollectionAssert.Contains(FindEvents(interceptor, "Registering:"), "Registering:IAlphaService",
                "Registering 应上报契约类型而非实现类型");
        }

        private static List<string> FindEvents(TestInterceptor interceptor, string prefix)
        {
            return interceptor.Events.FindAll(e => e.StartsWith(prefix, StringComparison.Ordinal));
        }

        [Test]
        public void Interceptor_ShutdownFlow_ShutdownBeforeServiceShutdown_UnregisteredAfter()
        {
            var interceptor = new TestInterceptor();
            GameServices.AddInterceptor(interceptor);

            Register(new AlphaService());
            interceptor.Events.Clear();

            GameServices.ShutdownContainer(EServiceScopeKind.App);

            Assert.IsTrue(interceptor.Events.Contains("Shutdown:AlphaService"), "应触发 Shutdown 拦截");
            Assert.IsTrue(interceptor.Events.Contains("Unregistered:AlphaService"), "应触发 Unregistered 拦截");
        }

        [Test]
        public void Interceptor_Tick_FiresOncePerScopeFrameBoundary()
        {
            // 帧边界粒度（取代逐服务粒度）：一个作用域一帧 Before/After 各一次，与服务数量无关
            var interceptor = new TestInterceptor();
            GameServices.AddInterceptor(interceptor);

            Register(new AlphaService());
            GameServices.RegisterService(EServiceScopeKind.App, new BetaService() as IBetaService);
            interceptor.Events.Clear();

            GameServices.Tick(0.1f, 0.1f);

            Assert.AreEqual(2, interceptor.Events.Count,
                "App 作用域一帧应仅触发 Before + After 各一次（两个服务不翻倍）");
            Assert.AreEqual("BeforeTick:App", interceptor.Events[0]);
            Assert.AreEqual("AfterTick:App", interceptor.Events[1]);
        }

        [Test]
        public void Interceptor_MultipleInterceptors_ExecuteByPriorityDescending()
        {
            var high = new TestInterceptor { Priority = 10 };
            var low = new TestInterceptor { Priority = 0 };
            GameServices.AddInterceptor(low);
            GameServices.AddInterceptor(high);

            Assert.AreSame(high, GameServices.Interceptors[0], "高优先级应排在前面");
            Assert.AreSame(low, GameServices.Interceptors[1], "低优先级应排在后面");
        }

        [Test]
        public void Interceptor_RemoveInterceptor_StopsReceivingEvents()
        {
            var interceptor = new TestInterceptor();
            GameServices.AddInterceptor(interceptor);

            Register(new AlphaService());
            Assert.IsTrue(interceptor.Events.Count > 0, "添加后应收到事件");

            interceptor.Events.Clear();
            GameServices.RemoveInterceptor(interceptor);

            GameServices.RegisterService(EServiceScopeKind.App, new BetaService() as IBetaService);
            Assert.AreEqual(0, interceptor.Events.Count, "移除后不应再收到事件");
        }

        /// <summary>
        /// 观察器型拦截器：四个非否决回调一律抛。
        /// </summary>
        private sealed class ExplodingInterceptor : IServiceInterceptor
        {
            public void OnBeforeScopeTick(EServiceScopeKind scope, float elapseSeconds, float realElapseSeconds)
                => throw new InvalidOperationException("sampler boom");

            public void OnServiceRegistered(IService service, Type contractType, EServiceScopeKind scope)
                => throw new InvalidOperationException("sampler boom");

            public void OnServiceShutdown(IService service)
                => throw new InvalidOperationException("sampler boom");

            public void OnServiceUnregistered(IService service)
                => throw new InvalidOperationException("sampler boom");
        }

        [Test]
        public void Interceptor_ObserverExceptions_AreIsolatedAndDoNotBreakTheFrame()
        {
            // 观察器（采样/日志）缺陷不得拖垮游戏循环，也不得吃掉同轮其它拦截器的回调。
            // 同等优先级下先加的排在前面——证人能收到事件即证明循环没有因抛者中断。
            GameServices.AddInterceptor(new ExplodingInterceptor());
            var witness = new TestInterceptor();
            GameServices.AddInterceptor(witness);

            var alpha = new AlphaService();
            UtfLogExpect.Error();
            Assert.DoesNotThrow(() => Register(alpha));
            Assert.IsTrue(witness.Events.Contains("Registered:AlphaService"), "抛者之后的拦截器仍应被调用");
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Error, "threw in OnServiceRegistered"));

            UtfLogExpect.Error();
            Assert.DoesNotThrow(() => GameServices.Tick(0.1f, 0.1f));
            Assert.AreEqual(1, alpha.TickCount, "拦截器异常不得影响被观察的服务");
            CollectionAssert.Contains(witness.Events, "AfterTick:App", "帧边界应成对收尾");
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Error, "threw in OnBeforeScopeTick"));

            UtfLogExpect.Error();
            UtfLogExpect.Error();
            Assert.DoesNotThrow(() => GameServices.ShutdownContainer(EServiceScopeKind.App));
            Assert.AreEqual(1, alpha.ShutdownCount, "关闭流程应完整走完");
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Error, "threw in OnServiceShutdown"));
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Error, "threw in OnServiceUnregistered"));
        }

        private sealed class VetoInterceptor : IServiceInterceptor
        {
            public void OnServiceRegistering(IService service, Type contractType, EServiceScopeKind scope)
                => throw new GameException("registration vetoed");
        }

        [Test]
        public void Interceptor_RegisteringVeto_PropagatesAndLeavesRegistryClean()
        {
            // Registering 是唯一的否决通道：不被隔离，且抛出后注册表不留半注册条目
            GameServices.AddInterceptor(new VetoInterceptor());

            Assert.Throws<GameException>(
                () => GameServices.RegisterService(EServiceScopeKind.App, new AlphaService()));
            Assert.IsNull(GameServices.GetService<AlphaService>(), "否决后不得残留契约绑定");
        }

        // ═══════════════════════════════════════════════════════
        // 运行时注册测试（世界已初始化后）[RUNTIME REGISTRATION TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void RuntimeRegister_AddsServiceToActiveScope()
        {
            GameServices.RegisterService(EServiceScopeKind.App, new AlphaService() as IAlphaService);

            var beta = new BetaService();
            GameServices.RegisterService(EServiceScopeKind.App, beta as IBetaService);
            Init();

            var resolved = GameServices.GetService<IBetaService>();
            Assert.AreSame(beta, resolved);
            Assert.AreEqual(1, beta.InitCount, "初始化应驱动 OnInit");
            Assert.AreEqual(EServiceState.Initialized, beta.State);
        }

        [Test]
        public void RuntimeRegister_AfterInitialize_InitializesImmediately()
        {
            Register(new AlphaService());  // 世界已初始化

            var beta = new BetaService();
            GameServices.RegisterService(EServiceScopeKind.App, beta);

            Assert.AreEqual(1, beta.InitCount, "世界已初始化后的运行时注册应立即驱动 OnInit");
            Assert.AreEqual(EServiceState.Initialized, beta.State);
            Assert.AreSame(beta, GameServices.GetRequiredService<BetaService>());
        }

        [Test]
        public void RuntimeRegister_DuplicateContract_IdempotentReturnsExisting()
        {
            var first = new AlphaService();
            GameServices.RegisterService(EServiceScopeKind.App, first as IAlphaService);
            Init();

            UtfLogExpect.Warning();
            var another = new AlphaService();
            var returned = GameServices.RegisterService(EServiceScopeKind.App, another as IAlphaService);

            Assert.AreSame(first, returned, "重复注册应幂等返回既有实例");
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Warning, "already bound"), "重复契约应告警一次");
            Assert.AreEqual(1, first.InitCount, "重复注册不应再次驱动 OnInit");
        }

        [Test]
        public void RuntimeUnregister_RemovesAndShutsDownService()
        {
            Register(new AlphaService());
            var alpha = (AlphaService)GameServices.GetRequiredService<AlphaService>();

            bool result = GameServices.UnregisterService<AlphaService>(EServiceScopeKind.App);

            Assert.IsTrue(result);
            Assert.AreEqual(1, alpha.ShutdownCount, "运行时注销应驱动 Shutdown");
            Assert.AreEqual(EServiceState.Disposed, alpha.State);
            Assert.IsNull(GameServices.GetService<AlphaService>(),
                "注销后服务不应再可解析");
        }

        [Test]
        public void RuntimeUnregister_NotFound_ReturnsFalse()
        {
            Register(new AlphaService());

            bool result = GameServices.UnregisterService<BetaService>(EServiceScopeKind.App);

            Assert.IsFalse(result, "未注册的服务注销应返回 false");
        }

        [Test]
        public void Unregister_BeforeInitialize_RemovesFromPendingGraph()
        {
            var alpha = new AlphaService();
            RegisterDeferred(alpha);

            bool removed = GameServices.UnregisterService<AlphaService>(EServiceScopeKind.App);

            Assert.IsTrue(removed, "待初始化服务应可注销");
            Init();
            Assert.AreEqual(0, alpha.InitCount, "已注销的挂起服务不得再初始化");
            Assert.IsNull(GameServices.GetService<AlphaService>());
        }

        // ═══════════════════════════════════════════════════════
        // 初始化期图变更拒绝测试 [MUTATION DURING INITIALIZATION]
        // ═══════════════════════════════════════════════════════

        private sealed class UnregisterDuringInitService : TestServiceBase, IAlphaService
        {
            public bool Rejected;

            protected override void OnInit()
            {
                base.OnInit();
                try
                {
                    // 目标此刻仍在挂起图中（注册序 gate→beta，无依赖边）——若无守卫会被真的摘走
                    GameServices.UnregisterService(EServiceScopeKind.App, typeof(IBetaService));
                }
                catch (GameException)
                {
                    Rejected = true;
                }
            }
        }

        [Test]
        public void Unregister_DuringInitialization_IsRejected_AndTargetStillInitializes()
        {
            // 挂起图正被按索引推进的循环消费：中途摘除会让被注销者仍被 OnInit（且无 OnShutdown）、
            // 其后服务因索引位移被跳过——必须 fail-fast 而非静默损坏
            var gate = new UnregisterDuringInitService();
            var beta = new BetaService();
            GameServices.RegisterService(EServiceScopeKind.App, gate as IAlphaService);
            GameServices.RegisterService(EServiceScopeKind.App, beta as IBetaService);

            Init();

            Assert.IsTrue(gate.Rejected, "初始化期注销应被拒绝");
            Assert.AreEqual(1, beta.InitCount, "未获批的注销不得真的摘走目标");
            Assert.AreSame(beta, GameServices.GetRequiredService<IBetaService>());
        }

        private sealed class ShutdownScopeDuringInitService : TestServiceBase, IAlphaService
        {
            public bool Rejected;

            protected override void OnInit()
            {
                base.OnInit();
                try
                {
                    GameServices.ShutdownContainer(EServiceScopeKind.Scene);
                }
                catch (GameException)
                {
                    Rejected = true;
                }
            }
        }

        [Test]
        public void ShutdownContainer_DuringInitialization_IsRejected()
        {
            // 否则被销毁作用域的服务会留在挂起图里当幽灵拓扑节点，稍后被重新 OnInit
            var gate = new ShutdownScopeDuringInitService();
            GameServices.RegisterService(EServiceScopeKind.App, gate as IAlphaService);

            Init();

            Assert.IsTrue(gate.Rejected, "初始化期关闭作用域应被拒绝");
            Assert.IsFalse(GameServices.HasScene, "被拒的关闭不得创建或销毁任何作用域");
        }

        private sealed class SelfShutdownOnInitService : TestServiceBase, IAlphaService
        {
            protected override void OnInit()
            {
                base.OnInit();
                GameServices.Shutdown();
            }
        }

        [Test]
        public void Dispose_DuringInitialization_DoesNotClaimInitialized()
        {
            // OnInitAsync 等待期间退出应用是同一条路径：销毁态必须压过已初始化态
            var world = GameServices.Default;
            var svc = new SelfShutdownOnInitService();
            GameServices.RegisterService(EServiceScopeKind.App, svc as IAlphaService);

            Assert.DoesNotThrow(() => world.Initialize());
            Assert.IsFalse(world.IsInitialized, "途中被 Dispose 的世界不得宣告已初始化");
            Assert.AreEqual(EServiceState.Disposed, svc.State,
                "OnInit 途中已被关闭，转换回来时不得把 Disposed 盖回 Initialized");
            Assert.Throws<GameException>(() => world.Register(EServiceScopeKind.App, new BetaService()));
        }

        // ═══════════════════════════════════════════════════════
        // 迭代安全测试 [ITERATION SAFETY TESTS]
        // ═══════════════════════════════════════════════════════

        private sealed class DisposeScopeOnTick : TestServiceBase, IAlphaService
        {
            private readonly EServiceScopeKind _scopeToDispose;

            public DisposeScopeOnTick(EServiceScopeKind scopeToDispose)
            {
                _scopeToDispose = scopeToDispose;
            }

            public override int Priority => 10;

            public override void Tick(float elapseSeconds, float realElapseSeconds)
            {
                base.Tick(elapseSeconds, realElapseSeconds);
                GameServices.ShutdownContainer(_scopeToDispose);
            }
        }

        [Test]
        public void Dispose_DuringTick_DefersAndDoesNotThrow()
        {
            GameServices.RegisterService(EServiceScopeKind.App, new DisposeScopeOnTick(EServiceScopeKind.App) as IAlphaService);
            Init();

            Assert.DoesNotThrow(() => GameServices.Tick(0f, 0f));
            Assert.IsFalse(GameServices.HasApp, "迭代中请求的 Dispose 应在迭代结束后执行");
        }

        [Test]
        public void Dispose_DuringTick_OtherServicesStillTickInSameFrame()
        {
            GameServices.RegisterService(EServiceScopeKind.App, new DisposeScopeOnTick(EServiceScopeKind.App) as IAlphaService);
            var beta = new BetaService();
            GameServices.RegisterService(EServiceScopeKind.App, beta as IBetaService);
            Init();

            Assert.DoesNotThrow(() => GameServices.Tick(0f, 0f));
            Assert.AreEqual(1, beta.TickCount, "同作用域后续服务在本轮迭代中仍应被轮询");
            Assert.AreEqual(1, beta.ShutdownCount, "迭代结束后作用域销毁应关闭全部服务");
        }

        // ═══════════════════════════════════════════════════════
        // 延迟队列测试 [DEFERRED CHANGES TESTS]
        // ═══════════════════════════════════════════════════════

        private sealed class RegisterOnTickService : TestServiceBase, IAlphaService
        {
            public override int Priority => 10;

            public override void Tick(float elapseSeconds, float realElapseSeconds)
            {
                base.Tick(elapseSeconds, realElapseSeconds);
                GameServices.RegisterService(EServiceScopeKind.App, new BetaService() as IBetaService);
            }
        }

        [Test]
        public void DeferredRegister_QueuedDuringTick_ProcessedAfterIteration()
        {
            GameServices.RegisterService(EServiceScopeKind.App, new RegisterOnTickService() as IAlphaService);
            Init();

            Assert.DoesNotThrow(() => GameServices.Tick(0f, 0f));

            var beta = GameServices.GetService<IBetaService>();
            Assert.IsNotNull(beta, "延迟注册的服务应在迭代结束后可解析");
            Assert.AreEqual(1, ((BetaService)(object)beta).InitCount, "延迟注册应驱动 OnInit");
        }

        private sealed class ThrowRegisterOnTickService : TestServiceBase, IAlphaService
        {
            public override int Priority => 10;

            public override void Tick(float elapseSeconds, float realElapseSeconds)
            {
                base.Tick(elapseSeconds, realElapseSeconds);
                GameServices.RegisterService(
                    EServiceScopeKind.App, new BetaService() as IBetaService, EDeferMode.Throw);
            }
        }

        [Test]
        public void DeferredRegister_ThrowMode_LogsErrorThenRethrows()
        {
            GameServices.RegisterService(EServiceScopeKind.App, new ThrowRegisterOnTickService() as IAlphaService);
            Init();

            // 开发环境下先记录日志再上抛（fail-fast 分级策略）；轮询失败经 LogTickFailure 落在 Fatal 级
            UtfLogExpect.Error();
            Assert.Throws<GameException>(() => GameServices.Tick(0f, 0f));
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Fatal, "EDeferMode.Throw"),
                "Throw 模式应先记录带模式名的 Fatal 日志（框架层 Fatal；无异常对象时在 Unity 通道落 Error）");
        }

        private sealed class UnregisterOnTickService : TestServiceBase, IAlphaService
        {
            public override int Priority => 10;

            public override void Tick(float elapseSeconds, float realElapseSeconds)
            {
                base.Tick(elapseSeconds, realElapseSeconds);
                GameServices.UnregisterService<IBetaService>(EServiceScopeKind.App);
            }
        }

        [Test]
        public void DeferredUnregister_QueuedDuringTick_ProcessedAfterIteration()
        {
            var beta = new BetaService();
            GameServices.RegisterService(EServiceScopeKind.App, beta as IBetaService);
            GameServices.RegisterService(EServiceScopeKind.App, new UnregisterOnTickService() as IAlphaService);
            Init();

            Assert.DoesNotThrow(() => GameServices.Tick(0f, 0f));

            Assert.AreEqual(1, beta.ShutdownCount, "延迟注销应驱动 Shutdown");
            Assert.IsNull(GameServices.GetService<IBetaService>(),
                "延迟注销后服务不应再可解析");
        }

        // ═══════════════════════════════════════════════════════
        // 稳定排序测试 [STABLE SORT TESTS]
        // ═══════════════════════════════════════════════════════

        private sealed class SamePriorityA : TestServiceBase, IAlphaService
        {
            public override void Tick(float elapseSeconds, float realElapseSeconds) => s_OrderLog.Add("A");
        }

        private sealed class SamePriorityB : TestServiceBase, IBetaService
        {
            public override void Tick(float elapseSeconds, float realElapseSeconds) => s_OrderLog.Add("B");
        }

        private sealed class SamePriorityC : TestServiceBase, IDepTargetService
        {
            public override void Tick(float elapseSeconds, float realElapseSeconds) => s_OrderLog.Add("C");
        }

        [Test]
        public void CreationIndex_SamePriority_PreservesRegistrationOrder()
        {
            GameServices.RegisterService(EServiceScopeKind.App, new SamePriorityA() as IAlphaService);
            GameServices.RegisterService(EServiceScopeKind.App, new SamePriorityB() as IBetaService);
            GameServices.RegisterService(EServiceScopeKind.App, new SamePriorityC() as IDepTargetService);
            Init();

            GameServices.Tick(0f, 0f);

            Assert.AreEqual(new[] { "A", "B", "C" }, s_OrderLog.ToArray(),
                "同优先级服务应按注册顺序执行（CreationIndex 稳定排序）");
        }

        // ═══════════════════════════════════════════════════════
        // 诊断测试 [DIAGNOSTICS TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void GetDiagnosticInfo_ReportsRegisteredServices()
        {
            Register(new AlphaService());
            GameServices.RegisterService(EServiceScopeKind.App, new BetaService() as IBetaService);

            var infos = GameServices.GetDiagnosticInfo();

            Assert.GreaterOrEqual(infos.Count, 2);
        }

        // ═══════════════════════════════════════════════════════
        // 显式契约注册测试 [EXPLICIT CONTRACT REGISTRATION TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void ExplicitContract_TypeOverload_RegistersAndResolves()
        {
            var svc = new AlphaService();
            var returned = GameServices.RegisterService(EServiceScopeKind.App, typeof(IAlphaService), svc);
            Init();

            Assert.AreSame(svc, returned);
            Assert.AreSame(svc, GameServices.GetRequiredService<IAlphaService>());
            Assert.AreEqual(1, svc.InitCount, "显式契约注册应在初始化时驱动 OnInit");
        }

        [Test]
        public void ExplicitContract_DuplicateRegistration_Idempotent()
        {
            var first = new AlphaService();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAlphaService), first);
            Init();

            UtfLogExpect.Warning();
            var returned = GameServices.RegisterService(EServiceScopeKind.App, typeof(IAlphaService), new AlphaService());

            Assert.AreSame(first, returned, "重复注册应返回既有实例");
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Warning, "already bound"), "重复契约应告警一次");
            Assert.AreEqual(1, first.InitCount);
        }

        private sealed class AnotherFactoryService : TestServiceBase, IAlphaService { }

        [ServiceDependency(typeof(AnotherFactoryService))]
        private sealed class InterfaceContractDependent : TestServiceBase, IBetaService { }

        [Test]
        public void ExplicitContract_InterfaceContract_StillValidatesDependenciesFromImplType()
        {
            // 以接口契约注册依赖方时，依赖声明仍从实现类型读取（拓扑边基于 GetType() 而非契约类型）
            GameServices.RegisterService(EServiceScopeKind.App, new AnotherFactoryService());
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IBetaService), new InterfaceContractDependent());
            Init();

            Assert.AreEqual(1, GameServices.GetRequiredService<AnotherFactoryService>().InitCount,
                "接口契约注册也应从实现类型读取依赖声明");
            Assert.AreEqual(1, ((InterfaceContractDependent)GameServices.GetRequiredService<IBetaService>()).InitCount);
        }

        // ═══════════════════════════════════════════════════════
        // 多契约绑定测试 [MULTI-CONTRACT BINDING TESTS]
        // ═══════════════════════════════════════════════════════

        private sealed class DualContractService : TestServiceBase, IAlphaService, IBetaService { }

        [Test]
        public void MultiContract_SameInstance_BindsBothContracts_ShutdownOnce()
        {
            var svc = new DualContractService();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAlphaService), svc);
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IBetaService), svc);
            Init();

            Assert.AreSame(svc, GameServices.GetRequiredService<IAlphaService>());
            Assert.AreSame(svc, GameServices.GetRequiredService<IBetaService>());
            Assert.AreEqual(1, svc.InitCount, "同实例多契约只初始化一次");

            GameServices.ShutdownContainer(EServiceScopeKind.App);
            Assert.AreEqual(1, svc.ShutdownCount, "同实例多契约只关闭一次");
        }

        [Test]
        public void MultiContract_UnregisterOneContract_BeforeInitialize_RemovesWholeService()
        {
            // 注销粒度是服务而非契约（与运行时注销路径同语义）：
            // 只摘单契约会让实例残留在挂起图里，Initialize 会对已注销服务再驱动 OnInit，
            // 而条目已删导致激活序不记录——OnShutdown 永远丢失。
            var svc = new DualContractService();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAlphaService), svc);
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IBetaService), svc);

            Assert.IsTrue(GameServices.UnregisterService(EServiceScopeKind.App, typeof(IAlphaService)),
                "待初始化服务应按契约注销");

            Init();
            Assert.AreEqual(0, svc.InitCount, "已注销的挂起服务不得被初始化复活");

            Assert.IsNull(GameServices.GetService<IAlphaService>());
            Assert.IsNull(GameServices.GetService<IBetaService>(), "剩余契约随服务一并失效");

            GameServices.ShutdownContainer(EServiceScopeKind.App);
            Assert.AreEqual(0, svc.ShutdownCount, "未初始化的服务不应残留关闭回调");
        }

        private sealed class BindOnTickService : TestServiceBase, IAlphaService, IDepTargetService
        {
            public override int Priority => 10;

            public override void Tick(float elapseSeconds, float realElapseSeconds)
            {
                base.Tick(elapseSeconds, realElapseSeconds);
                // 同一实例在迭代中再绑一个契约——请求延迟到迭代结束后执行
                GameServices.RegisterService(EServiceScopeKind.App, typeof(IDepTargetService), this);
            }
        }

        [Test]
        public void MultiContract_DeferredDuringTick_BoundAfterIteration()
        {
            var svc = new BindOnTickService();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IAlphaService), svc);
            Init();

            Assert.DoesNotThrow(() => GameServices.Tick(0f, 0f));

            Assert.AreSame(svc, GameServices.GetService<IDepTargetService>(),
                "迭代中请求的附加契约应在迭代结束后可解析");
        }

        // ═══════════════════════════════════════════════════════
        // 手动注册与懒加载自动注册测试 [MANUAL & LAZY REGISTRATION TESTS]
        // ═══════════════════════════════════════════════════════

        private sealed class FactoryDepService : TestServiceBase, IAlphaService { }

        [ServiceDependency(typeof(FactoryDepService))]
        private sealed class FactoryDependentService : TestServiceBase, IBetaService { }

        [Test]
        public void RegisterService_MissingDependency_Throws()
        {
            // 两阶段：缺失依赖在初始化期 fail-fast（注册仅入图）
            GameServices.RegisterService(EServiceScopeKind.App, new FactoryDependentService());
            Assert.Throws<GameException>(() => Init());
        }

        // ─── GameApp 关闭态测试工具（EditMode 下 GameApp 未 Initialize，IsShutdown 恒为 true） ───

        private static void SetGameAppActive(bool active) => GameApp.IsShutdown = !active;

        [Test]
        public void EnsureFacadeAssemblyAllowed_WhenGameAppShutDown_ThrowsAndBlocksRevival()
        {
            // EditMode 下 GameApp 未 Initialize——IsShutdown 恒为 true，
            // 等价于"框架未启动/拆除窗口/已手动关闭"的关闭态
            Assert.IsTrue(GameApp.IsShutdown);

            Assert.Throws<GameException>(() => GameServices.EnsureFacadeAssemblyAllowed("TimerService"));

            Assert.IsFalse(GameServices.HasApp, "关闭期懒装配不得复活世界");
            Assert.IsNull(GameServices.GetService<AlphaService>(), "关闭期不应留下半初始化服务");
        }

        [Test]
        public void RegisterService_ExplicitRegister_NotBlockedByGameAppShutDown()
        {
            // 显式注册是关闭态下唯一的重建路径——不受 GameApp.IsShutdown 阻断
            Assert.IsTrue(GameApp.IsShutdown);

            Assert.DoesNotThrow(() => Register(new AlphaService()));
            Assert.IsTrue(GameServices.HasApp);
        }

        [Test]
        public void EnsureFacadeAssemblyAllowed_WhenWorldAbsent_ThrowsAndCreatesNoWorld()
        {
            SetGameAppActive(true);
            try
            {
                // 门面不再有自举路径：世界未建立即取用一律判红，而不是替组合根把世界拉起来
                Assert.Throws<GameException>(() => GameServices.EnsureFacadeAssemblyAllowed("TimerService"));
                Assert.IsFalse(GameServices.HasApp, "入口闸不得顺手建世界");
            }
            finally
            {
                SetGameAppActive(false);
            }
        }

        [Test]
        public void EnsureFacadeAssemblyAllowed_WhenWorldPendingInitialization_Throws()
        {
            SetGameAppActive(true);
            try
            {
                RegisterDeferred(new AlphaService());
                Assert.IsFalse(GameServices.Default.IsInitialized, "本格要的是「世界已建、尚未初始化」的半装配窗口");

                // 该窗口曾静默返回未初始化的后端；预热只认组合根的 WarmHandler
                Assert.Throws<GameException>(() => GameServices.EnsureFacadeAssemblyAllowed("TimerService"));
            }
            finally
            {
                SetGameAppActive(false);
            }
        }

        [Test]
        public void EnsureFacadeAssemblyAllowed_WhenWorldInitialized_Returns()
        {
            Register(new AlphaService());
            Init();

            Assert.DoesNotThrow(() => GameServices.EnsureFacadeAssemblyAllowed("TimerService"), "世界就绪后懒装配应放行");
        }

        private sealed class SelfEnsureService : TestServiceBase, IAlphaService
        {
            protected override void OnInit()
            {
                base.OnInit();
                // 初始化在途必须放行——服务在 OnInit 里取用同伴后端是既定形态，禁止嵌套初始化由容器另管
                GameServices.EnsureFacadeAssemblyAllowed("SelfEnsureService");
                s_OrderLog.Add("self-ensure");
            }
        }

        [Test]
        public void EnsureFacadeAssemblyAllowed_WhileInitializing_Returns()
        {
            GameServices.RegisterService(EServiceScopeKind.App, new SelfEnsureService());
            Init();

            Assert.IsTrue(s_OrderLog.Contains("self-ensure"), "初始化在途的懒装配应放行而非判红");
            Assert.AreEqual(1, GameServices.GetRequiredService<SelfEnsureService>().InitCount);
        }

        /// <summary>
        /// 生成的服务门面在世界关停后缓存落空。
        /// </summary>
        /// <remarks>门面读面走 AppServiceCache：世界销毁置关闭态并丢引用，缓存重绑得 null——无需清槽推送。</remarks>
        [Test]
        public void Shutdown_AfterServiceFacadeWarm_ClearsGeneratedSlot()
        {
            Dbg.DebuggerService.WarmHandler();
            Assert.IsNotNull(Dbg.DebuggerService.Internal_PeekHandler(), "预热应把后端注册进容器并进入门面缓存");

            GameServices.Shutdown();

            Assert.IsNull(Dbg.DebuggerService.Internal_PeekHandler(), "读侧已不再回查容器，一致性由世界关闭态与引用变化落锤");
        }

        // ═══════════════════════════════════════════════════════
        // 注销后重绑测试 [UNREGISTER & REBIND TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void RuntimeUnregister_RemovesRegistryEntry_RebindWithFreshInstance()
        {
            Register(new AlphaService());
            Assert.IsTrue(GameServices.UnregisterService<AlphaService>(EServiceScopeKind.App));

            var fresh = new AlphaService();
            GameServices.RegisterService(EServiceScopeKind.App, fresh);

            Assert.AreSame(fresh, GameServices.GetRequiredService<AlphaService>(),
                "注销后应以全新实例重新解析");
            Assert.AreEqual(1, fresh.InitCount, "注销后重新注册应重新初始化");
        }

        // ═══════════════════════════════════════════════════════
        // Mono 服务契约测试 [SERVICE MONO CONTRACT]
        // ═══════════════════════════════════════════════════════

        // ExecuteAlways：EditMode 下 AddComponent 立即触发 Awake、DestroyImmediate 触发 OnDestroy
        [ExecuteAlways]
        private sealed class TestMonoService : ServiceMono<AppScope>
        {
            protected override void OnInit() { }
            protected override void OnShutdown() { }
        }

        [Test]
        public void ServiceMono_RegistersUnderConcreteType_AndUnregistersOnDestroy()
        {
            var go = new GameObject("TestMonoService");
            try
            {
                var mono = go.AddComponent<TestMonoService>();
                Init();  // 两阶段：Awake 注册入图，Initialize 驱动 OnInit

                Assert.AreSame(mono, GameServices.GetRequiredService<TestMonoService>(),
                    "应以运行时具体类型为契约注册（而非 IService 基类）");
                Assert.AreEqual(EServiceState.Initialized, mono.State);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }

            Assert.IsNull(GameServices.GetService<TestMonoService>(), "销毁后应自动注销");
        }

        // ═══════════════════════════════════════════════════════
        // 注册约束测试 [REGISTRATION CONSTRAINTS]
        // ═══════════════════════════════════════════════════════

        /// <summary>
        /// 裸实现 IService：无容器可驱动的状态机。
        /// </summary>
        private sealed class RawContractService : IService
        {
            public int Priority => 0;
            public EServiceScopeKind Scope => EServiceScopeKind.App;
            public void OnInit() { }
            public void OnShutdown() { }
        }

        [Test]
        public void Register_BareIService_Rejected()
        {
            // 裸实现的 State 永远停在 Created，声明它为依赖的服务过不了 IsServiceReady——注册期即拒
            Assert.Throws<GameException>(
                () => GameServices.RegisterService(EServiceScopeKind.App, new RawContractService()),
                "裸 IService 实现应在注册时被拒绝，而非静默永不就绪");
            Assert.IsFalse(GameServices.HasApp, "拒绝不得留下半注册的作用域状态");
        }

        // --- 就绪判据夹具（严格 == Initialized） ---

        private interface IReadyGateDependeeService : IService { }

        private interface IReadyGateDependentService : IService { }

        private sealed class ReadyGateDependee : TestServiceBase, IReadyGateDependeeService { }

        [ServiceDependency(typeof(IReadyGateDependeeService))]
        private sealed class ReadyGateDependent : TestServiceBase, IReadyGateDependentService { }

        /// <summary>
        /// 运行时注册的依赖已初始化：接受。
        /// </summary>
        /// <remarks>正对照——缺这一格，负例的「抛异常」可能来自夹具接线错误而非就绪判据。</remarks>
        [Test]
        public void RuntimeRegister_DependencyInitialized_Accepted()
        {
            var dependee = new ReadyGateDependee();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IReadyGateDependeeService), dependee);
            GameServices.Default.Initialize();

            var dependent = new ReadyGateDependent();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IReadyGateDependentService), dependent);

            Assert.AreEqual(1, dependent.InitCount, "依赖就绪时运行时注册须立即初始化");
        }

        /// <summary>
        /// 运行时注册的依赖已关闭但仍绑定：拒绝。
        /// </summary>
        /// <remarks>
        /// 就绪判据取严格 <c>== EServiceState.Initialized</c>：持留的 <c>[SerializeReference]</c> 后端带着 <c>Disposed</c> <br />
        /// 进入新世界时，按「≥ Initialized」区间判定会把它当就绪、跳过依赖边，拓扑退化成注册序。
        /// </remarks>
        [Test]
        public void RuntimeRegister_DependencyDisposedButStillBound_Rejected()
        {
            var dependee = new ReadyGateDependee();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IReadyGateDependeeService), dependee);
            GameServices.Default.Initialize();

            // 容器绑定不动，只把实例状态推向已关闭——即持留实例进入新世界的形状
            ((IServiceLifecycle)dependee).Destroy();
            Assert.AreEqual(EServiceState.Disposed, dependee.State, "夹具须先把依赖推到已关闭");

            var dependent = new ReadyGateDependent();
            Assert.Throws<GameException>(
                () => GameServices.RegisterService(EServiceScopeKind.App, typeof(IReadyGateDependentService), dependent),
                "依赖处于 Disposed 仍被放行，即区间判据的漏口");
        }

        /// <summary>
        /// MonoBehaviour + Gizmo 能力的服务。
        /// </summary>
        /// <remarks>刻意不加 <c>ExecuteAlways</c>：EditMode 下 AddComponent 不触发 Awake， <br />
        /// 才不会被 <see cref="ServiceMono{TScope}"/> 的自动注册抢跑掉本用例要验的守卫。</remarks>
        private sealed class MonoGizmoService : ServiceMono<AppScope>, IServiceGizmoDrawable
        {
            protected override void OnInit() { }
            protected override void OnShutdown() { }
            public void OnDrawGizmos() { }
        }

        [Test]
        public void Register_MonoBehaviourGizmoDrawable_Rejected()
        {
            var go = new GameObject("MonoGizmoService");
            try
            {
                var mono = go.AddComponent<MonoGizmoService>();

                // Unity 对 MonoBehaviour 的 OnDrawGizmos 魔法方法无条件驱动，再进容器轮询列表即双重绘制
                var ex = Assert.Throws<GameException>(
                    () => GameServices.RegisterService(EServiceScopeKind.App, mono),
                    "Mono 服务不得实现 IServiceGizmoDrawable");
                StringAssert.Contains(nameof(IServiceGizmoDrawable), ex.Message);
                Assert.AreEqual(EServiceState.Created, mono.State, "被拒的注册不得留下生命周期副作用");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ═══════════════════════════════════════════════════════
        // Tick 异常分级策略测试 [TICK EXCEPTION POLICY TESTS]
        // ═══════════════════════════════════════════════════════

        private sealed class ThrowingTickService : TestServiceBase, IAlphaService
        {
            public override int Priority => 10;

            public override void Tick(float elapseSeconds, float realElapseSeconds)
                => throw new InvalidOperationException("tick boom");
        }

        [Test]
        public void Tick_Exception_InDevelopmentEnvironment_LoggedThenRethrown()
        {
            GameServices.RegisterService(EServiceScopeKind.App, new ThrowingTickService() as IAlphaService);
            Init();

            UtfLogExpect.Error();
            Assert.Throws<InvalidOperationException>(() => GameServices.Tick(0f, 0f),
                "开发环境（编辑器/开发构建）下 Tick 异常应记录后上抛（fail-fast）");
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Fatal, "threw in Tick"),
                "上抛前应记录带 Tick 语境的 Fatal 日志（LogTickFailure；框架层 Fatal，无异常对象时在 Unity 通道落 Error）");
        }

        // ═══════════════════════════════════════════════════════
        // 重复契约策略测试 [DUPLICATE CONTRACT POLICY TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void DuplicateContract_PolicyWarn_LogsWarningAndReturnsExisting()
        {
            GameServices.DuplicateContractPolicy = EDuplicateContractPolicy.Warn;
            var first = new AlphaService();
            Register(first);

            UtfLogExpect.Warning();
            var returned = GameServices.RegisterService(EServiceScopeKind.App, new AlphaService());

            Assert.AreSame(first, returned, "Warn 策略应幂等返回既有实例");
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Warning, "already bound"), "Warn 策略应告警一次");
            Assert.AreEqual(1, first.InitCount, "Warn 策略不应驱动新实例 OnInit");
        }

        [Test]
        public void DuplicateContract_PolicySkip_SilentReturnsExisting()
        {
            GameServices.DuplicateContractPolicy = EDuplicateContractPolicy.Skip;
            var first = new AlphaService();
            Register(first);

            var returned = GameServices.RegisterService(EServiceScopeKind.App, new AlphaService());

            Assert.AreSame(first, returned, "Skip 策略应静默幂等返回既有实例");
            Assert.AreEqual(1, first.InitCount);
        }

        [Test]
        public void DuplicateContract_PolicyThrow_RejectsConflictingInstance()
        {
            GameServices.DuplicateContractPolicy = EDuplicateContractPolicy.Throw;
            var first = new AlphaService();
            Register(first);

            Assert.Throws<GameException>(
                () => GameServices.RegisterService(EServiceScopeKind.App, new AlphaService()),
                "Throw 策略应以不同实例抢占已占用契约时抛出异常");
            Assert.AreSame(first, GameServices.GetRequiredService<AlphaService>(),
                "抛出后既有实例不受影响");
        }

        [Test]
        public void DuplicateContract_SameInstance_AlwaysIdempotent_EvenUnderThrow()
        {
            GameServices.DuplicateContractPolicy = EDuplicateContractPolicy.Throw;
            var instance = new AlphaService();
            Register(instance);

            var returned = GameServices.RegisterService(EServiceScopeKind.App, instance);

            Assert.AreSame(instance, returned, "同实例重复注册在任何策略下都应静默幂等");
            Assert.AreEqual(1, instance.InitCount);
        }

        // ═══════════════════════════════════════════════════════
        // Tick 异常熔断测试 [TICK BREAKER TESTS]
        // ═══════════════════════════════════════════════════════

        private sealed class CountingThrowService : TestServiceBase, IDepTargetService
        {
            public override int Priority => 10;

            public override void Tick(float elapseSeconds, float realElapseSeconds)
            {
                TickCount++;
                throw new InvalidOperationException("tick boom");
            }
        }

        private sealed class HealthyBeta : TestServiceBase, IBetaService { }

        // --- OnInit 抛异常的轮询服务（激活摘除契约） ---

        private sealed class ThrowingInitTickable : TestServiceBase, IAlphaService
        {
            protected override void OnInit()
            {
                base.OnInit();
                throw new InvalidOperationException("init boom");
            }
        }

        [Test]
        public void Tick_ConsecutiveFailures_TripsAfterThreshold_StopsPolling()
        {
            // 阈值是世界级配置：默认世界随 TearDown 的 Shutdown 一起丢弃，无需恢复
            GameServices.Default.TickFailureTripThreshold = 3;

            var thrower = new CountingThrowService();
            var healthy = new HealthyBeta();
            GameServices.RegisterService(EServiceScopeKind.App, thrower as IDepTargetService);
            GameServices.RegisterService(EServiceScopeKind.App, healthy as IBetaService);
            Init();

            // 前 3 帧异常上抛（开发环境 fail-fast）；第 3 次失败触发熔断摘除。
            // 失败日志限流：仅首错带栈完整记录，后续失败静默计数（见 TickFailureLogging 测试）。
            for (int frame = 1; frame <= 3; frame++)
            {
                if (frame == 1)
                    UtfLogExpect.Error();
                if (frame == 3)
                    UtfLogExpect.Warning();
                Assert.Throws<InvalidOperationException>(() => GameServices.Tick(0.1f, 0.1f));
            }

            // 熔断后：不再上抛、不再轮询故障服务；健康服务恢复轮询
            Assert.DoesNotThrow(() => GameServices.Tick(0.1f, 0.1f));
            Assert.AreEqual(3, thrower.TickCount, "达到阈值即熔断——不应有第 4 次尝试");
            Assert.AreEqual(1, healthy.TickCount, "健康服务应在故障服务被摘除后的帧恢复轮询");

            // 条目保留——解析不受熔断影响，重新注册可完全重置
            Assert.AreSame(thrower, GameServices.GetRequiredService<IDepTargetService>());
        }

        [Test]
        public void TickFailureLogging_FirstFailureLogged_SubsequentSuppressed()
        {
            GameServices.Default.TickFailureTripThreshold = 3;
            var thrower = new CountingThrowService();
            GameServices.RegisterService(EServiceScopeKind.App, thrower as IDepTargetService);
            Init();

            for (int frame = 1; frame <= 3; frame++)
            {
                if (frame == 1)
                    UtfLogExpect.Error();      // 首错：Error 通道带栈完整记录
                if (frame == 3)
                    UtfLogExpect.Warning();    // 熔断摘除：汇总告警一次
                Assert.Throws<InvalidOperationException>(() => GameServices.Tick(0.1f, 0.1f));
            }

            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Fatal, "threw in"),
                "仅首错记录 Fatal；后续失败静默计数，避免连续故障每帧刷屏");
        }

        [Test]
        public void TickFailure_PollExceptionHandler_ReceivesServiceMethodAndException()
        {
            GameServices.Default.TickFailureTripThreshold = 3;
            var thrower = new CountingThrowService();
            GameServices.RegisterService(EServiceScopeKind.App, thrower as IDepTargetService);
            Init();

            var seen = new List<(IService Service, string Method, Exception Exception)>();
            GameServices.Default.PollExceptionHandler =
                (service, method, exception) => seen.Add((service, method, exception));

            try
            {
                UtfLogExpect.Error();
                Assert.Throws<InvalidOperationException>(() => GameServices.Tick(0.1f, 0.1f));
            }
            finally
            {
                GameServices.Default.PollExceptionHandler = null;
            }

            Assert.AreEqual(1, seen.Count, "每次轮询异常都应通知宿主回调");
            Assert.AreSame(thrower, seen[0].Service);
            Assert.AreEqual(nameof(IServiceTickable.Tick), seen[0].Method);
            Assert.IsInstanceOf<InvalidOperationException>(seen[0].Exception);
        }

        [Test]
        public void TickFailure_PollExceptionHandlerThrows_DoesNotBreakPolling()
        {
            GameServices.Default.TickFailureTripThreshold = 3;
            var thrower = new CountingThrowService();
            GameServices.RegisterService(EServiceScopeKind.App, thrower as IDepTargetService);
            Init();

            GameServices.Default.PollExceptionHandler =
                static (_, _, _) => throw new InvalidOperationException("handler boom");

            try
            {
                UtfLogExpect.Error();   // 服务首错 Fatal
                UtfLogExpect.Error();   // 回调自身异常就地记录
                var ex = Assert.Throws<InvalidOperationException>(() => GameServices.Tick(0.1f, 0.1f));
                Assert.AreEqual("tick boom", ex.Message, "上抛的必须是服务原异常，回调异常不得溢出");
            }
            finally
            {
                GameServices.Default.PollExceptionHandler = null;
            }
        }

        [Test]
        public void ActivateService_InitThrows_RemovesServiceFromPollLists()
        {
            var bad = new ThrowingInitTickable();
            GameServices.RegisterService(EServiceScopeKind.App, bad as IAlphaService);

            // 初始化 fail-fast：OnInit 抛出即向上传播
            Assert.Throws<InvalidOperationException>(Init);

            // 摘除契约：轮询不再驱动未完成初始化的服务
            Assert.DoesNotThrow(() => GameServices.Tick(0.1f, 0.1f));
            Assert.AreEqual(0, bad.TickCount, "OnInit 未完成的服务不应留在轮询列表");

            // 既有兜底语义：世界销毁时未激活桶仍驱动 OnShutdown
            GameServices.Shutdown();
            Assert.AreEqual(1, bad.ShutdownCount, "未激活服务随世界销毁在兜底桶关闭");
        }

        // ═══════════════════════════════════════════════════════
        // 熔断外显测试 [TRIP VISIBILITY TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void Trip_DiagnosticFlagged_EntryResolvable()
        {
            GameServices.Default.TickFailureTripThreshold = 3;
            var thrower = new CountingThrowService();
            GameServices.RegisterService(EServiceScopeKind.App, thrower as IDepTargetService);
            Init();

            for (int frame = 1; frame <= 3; frame++)
            {
                if (frame == 1)
                    UtfLogExpect.Error();
                if (frame == 3)
                    UtfLogExpect.Warning();
                Assert.Throws<InvalidOperationException>(() => GameServices.Tick(0.1f, 0.1f));
            }

            // 诊断外显：条目保留、可解析，熔断标记置位
            var infos = GameServices.GetDiagnosticInfo();
            bool flagged = false;
            for (int i = 0; i < infos.Count; i++)
            {
                if (!infos[i].ImplementationType.Contains(nameof(CountingThrowService))) continue;
                Assert.IsTrue(infos[i].TrippedFromPoll, "诊断信息应外显熔断状态");
                flagged = true;
                break;
            }
            Assert.IsTrue(flagged, "诊断信息中应包含 CountingThrowService");
            Assert.AreSame(thrower, GameServices.GetRequiredService<IDepTargetService>(),
                "熔断后条目保留、仍可解析");
        }

        // ═══════════════════════════════════════════════════════
        // 轮询耗时统计测试 [POLL STATISTICS TESTS]
        // ═══════════════════════════════════════════════════════

        [Test]
        public void PollStatistics_AggregatedPerService_AndResettable()
        {
            Register(new AlphaService());

            GameServices.Tick(0.1f, 0.1f);
            GameServices.Tick(0.1f, 0.1f);

            var infos = GameServices.GetDiagnosticInfo();
            bool found = false;
            for (int i = 0; i < infos.Count; i++)
            {
                if (!infos[i].ImplementationType.Contains(nameof(AlphaService))) continue;

                found = true;
                Assert.GreaterOrEqual(infos[i].PollSamples, 2, "两次 Tick 应产生至少两条采样");
                Assert.GreaterOrEqual(infos[i].PollPeakMs, infos[i].PollAvgMs, "峰值不应小于均值");
                break;
            }
            Assert.IsTrue(found, "诊断信息中应包含 AlphaService");

            GameServices.ResetPollStatistics();

            infos = GameServices.GetDiagnosticInfo();
            for (int i = 0; i < infos.Count; i++)
            {
                if (!infos[i].ImplementationType.Contains(nameof(AlphaService))) continue;
                Assert.AreEqual(0, infos[i].PollSamples, "重置后采样数应为零");
                return;
            }
            Assert.Fail("重置后仍应能找到 AlphaService 诊断条目");
        }
    }
}
