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

        // ═══════════════════════════════════════════════════════
        // 关闭顺序与状态测试 [SHUTDOWN TESTS]
        // ═══════════════════════════════════════════════════════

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

        // ═══════════════════════════════════════════════════════
        // 跨作用域测试 [CROSS SCOPE TESTS]
        // ═══════════════════════════════════════════════════════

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

        // ═══════════════════════════════════════════════════════
        // 初始化期图变更拒绝测试 [MUTATION DURING INITIALIZATION]
        // ═══════════════════════════════════════════════════════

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

        // ═══════════════════════════════════════════════════════
        // 延迟队列测试 [DEFERRED CHANGES TESTS]
        // ═══════════════════════════════════════════════════════

        // ═══════════════════════════════════════════════════════
        // 稳定排序测试 [STABLE SORT TESTS]
        // ═══════════════════════════════════════════════════════

        // ═══════════════════════════════════════════════════════
        // 诊断测试 [DIAGNOSTICS TESTS]
        // ═══════════════════════════════════════════════════════

        // ═══════════════════════════════════════════════════════
        // 显式契约注册测试 [EXPLICIT CONTRACT REGISTRATION TESTS]
        // ═══════════════════════════════════════════════════════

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

        // ═══════════════════════════════════════════════════════
        // 手动注册与懒加载自动注册测试 [MANUAL & LAZY REGISTRATION TESTS]
        // ═══════════════════════════════════════════════════════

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

        // ═══════════════════════════════════════════════════════
        // 注销后重绑测试 [UNREGISTER & REBIND TESTS]
        // ═══════════════════════════════════════════════════════

        // ═══════════════════════════════════════════════════════
        // Mono 服务契约测试 [SERVICE MONO CONTRACT]
        // ═══════════════════════════════════════════════════════

        // ═══════════════════════════════════════════════════════
        // 注册约束测试 [REGISTRATION CONSTRAINTS]
        // ═══════════════════════════════════════════════════════

        // --- 就绪判据夹具（严格 == Initialized） ---

        // ═══════════════════════════════════════════════════════
        // Tick 异常分级策略测试 [TICK EXCEPTION POLICY TESTS]
        // ═══════════════════════════════════════════════════════

        // ═══════════════════════════════════════════════════════
        // 重复契约策略测试 [DUPLICATE CONTRACT POLICY TESTS]
        // ═══════════════════════════════════════════════════════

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

        // ═══════════════════════════════════════════════════════
        // 熔断外显测试 [TRIP VISIBILITY TESTS]
        // ═══════════════════════════════════════════════════════

        // ═══════════════════════════════════════════════════════
        // 轮询耗时统计测试 [POLL STATISTICS TESTS]
        // ═══════════════════════════════════════════════════════

    }
}
