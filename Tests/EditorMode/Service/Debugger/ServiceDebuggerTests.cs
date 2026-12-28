using Aud = Moirai.Atropos.Audio;
using Dbg = Moirai.Atropos.Debugger;
using Loc = Moirai.Atropos.Localization;
using Moirai.Atropos;
using NUnit.Framework;
using Proc = Moirai.Atropos.Procedure;
using Res = Moirai.Atropos.Asset;
using Tim = Moirai.Atropos.Timer;

namespace Service.Debugger
{
    /// <summary>
    /// 服务调试器架构测试：IMGUI 视图适配契约、各服务调试视图生命周期与游戏内调试器注册表接入。
    /// </summary>
    /// <remarks>服务调试视图统一经各服务 <c>OnInit</c> 注册进游戏内调试器，不经 Inspector 宿主组件。</remarks>
    public sealed class ServiceDebuggerTests
    {
        [SetUp]
        public void SetUp()
        {
            // 注册实体自清：关默认世界 + 清门面槽（暖链/注册会跨夹具填槽，见 testing.md 夹具与隔离）
            GameServices.Shutdown();
            Dbg.DebuggerService.Internal_UseHandler(null);
        }

        [TearDown]
        public void TearDown()
        {
            GameServices.Shutdown();
            Dbg.DebuggerService.Internal_UseHandler(null);
        }

        #region 测试桩 [TEST FAKES]

        private sealed class TestServiceDebugView : Dbg.ServiceDebugView
        {
            public override string Title => "Test Service";

            public override bool IsReady => true;

            protected override void OnDrawContent()
            {
            }
        }

        private sealed class TestWindow : Dbg.IDebuggerWindow
        {
            public bool Initialized
            {
                get;
                private set;
            }

            public bool ShuttedDown
            {
                get;
                private set;
            }

            public void Initialize(params object[] args)
            {
                Initialized = true;
            }

            public void Shutdown()
            {
                ShuttedDown = true;
            }

            public void OnEnter()
            {
            }

            public void OnLeave()
            {
            }

            public void OnUpdate(float elapseSeconds, float realElapseSeconds)
            {
            }

            public UnityEngine.UIElements.VisualElement CreateView()
            {
                return new UnityEngine.UIElements.Label("Test Window");
            }
        }

        private sealed class PanelRegistryProbe : ServiceBase, Dbg.IServiceDebuggerPanels
        {
            public string PanelPath { get; } = "UnitTest/Panel Probe";
            public int RegisterCount { get; private set; }
            public int UnregisterCount { get; private set; }
            public TestWindow LastWindow { get; private set; }

            public void RegisterDebuggerPanels(Dbg.IDebuggerService debugger)
            {
                RegisterCount++;
                LastWindow = new TestWindow();
                debugger.RegisterDebuggerWindow(PanelPath, LastWindow);
            }

            public void UnregisterDebuggerPanels(Dbg.IDebuggerService debugger)
            {
                UnregisterCount++;
                debugger.UnregisterDebuggerWindow(PanelPath);
            }
        }

        #endregion

        #region 架构锁 [ARCHITECTURE LOCKS]

        [Test]
        public void Architecture_ServiceDebugViewImplementsDebuggerWindow()
        {
            Assert.IsTrue(typeof(Dbg.IDebuggerWindow).IsAssignableFrom(typeof(Dbg.ServiceDebugView)),
                "ServiceDebugView 应实现 IDebuggerWindow（IMGUI 视图经适配器接入游戏内调试器）");
        }

        [Test]
        public void Architecture_ServiceDebugView_AdapterExposesWrappedView()
        {
            var view = new TestServiceDebugView();
            var adapter = new Dbg.IMGUIDebuggerWindow(view);

            Assert.AreSame(view, adapter.View, "适配器应暴露被包装的视图实例");
        }

        [Test]
        public void Architecture_ServiceViews_ImplementIDebuggerWindow()
        {
            // 各服务模块的调试视图（放置于对应模块目录）均实现 IDebuggerWindow——OnInit 注册进游戏内调试器
            Assert.IsTrue(typeof(Dbg.IDebuggerWindow).IsAssignableFrom(typeof(Tim.TimerServiceDebuggerWindow)), "TimerServiceDebugView");
            Assert.IsTrue(typeof(Dbg.IDebuggerWindow).IsAssignableFrom(typeof(Res.AssetServiceDebuggerWindow)), "AssetServiceDebugView");
            Assert.IsTrue(typeof(Dbg.IDebuggerWindow).IsAssignableFrom(typeof(Aud.AudioServiceDebuggerWindow)), "AudioServiceDebugView");
            Assert.IsTrue(typeof(Dbg.IDebuggerWindow).IsAssignableFrom(typeof(Proc.ProcedureServiceDebuggerWindow)), "ProcedureServiceDebugView");
            Assert.IsTrue(typeof(Dbg.IDebuggerWindow).IsAssignableFrom(typeof(Loc.LocalizationInformationWindow)), "LocalizationServiceDebugView");
        }

        #endregion

        #region 视图契约 [VIEW CONTRACT]

        [Test]
        public void TimerView_WindowLifecycleMethods_DoNotThrow()
        {
            Tim.TimerServiceDebuggerWindow view = new Tim.TimerServiceDebuggerWindow();

            Assert.DoesNotThrow(() =>
            {
                view.Initialize();
                view.OnEnter();
                view.OnUpdate(0.016f, 0.016f);
                view.OnLeave();
                view.Shutdown();
            }, "服务未就绪时生命周期方法应安全跳过");
        }

        [Test]
        public void TimerView_CreateView_ReturnsThemedElementWhenServiceUnready()
        {
            Tim.TimerServiceDebuggerWindow view = new Tim.TimerServiceDebuggerWindow();

            UnityEngine.UIElements.VisualElement element = view.CreateView();

            Assert.IsNotNull(element, "服务未就绪时也应返回可挂载的提示视图");
        }

        [Test]
        public void ServiceViews_CreateView_ReturnNonNullWhenServiceUnready()
        {
            // EditMode 下服务未初始化——各视图应返回“未就绪”提示视图而非抛异常
            UnityEngine.UIElements.VisualElement resourceView = new Res.AssetServiceDebuggerWindow().CreateView();
            UnityEngine.UIElements.VisualElement audioView = new Aud.AudioServiceDebuggerWindow().CreateView();
            UnityEngine.UIElements.VisualElement procedureView = new Proc.ProcedureServiceDebuggerWindow().CreateView();
            UnityEngine.UIElements.VisualElement localizationView = new Loc.LocalizationInformationWindow().CreateView();
            UnityEngine.UIElements.VisualElement gameAppView = new Dbg.GameAppInformationWindow().CreateView();

            Assert.IsNotNull(resourceView, "AssetServiceDebugView");
            Assert.IsNotNull(audioView, "AudioServiceDebugView");
            Assert.IsNotNull(procedureView, "ProcedureServiceDebugView");
            Assert.IsNotNull(localizationView, "LocalizationServiceDebugView");
            Assert.IsNotNull(gameAppView, "GameAppInformationWindow");
        }

        [Test]
        public void View_WindowLifecycleMethods_DoNotThrow()
        {
            Dbg.ServiceDebugView view = new TestServiceDebugView();

            Assert.DoesNotThrow(() =>
            {
                view.Initialize();
                view.OnEnter();
                view.OnUpdate(0.016f, 0.016f);
                view.OnLeave();
                view.Shutdown();
            });
        }

        [Test]
        public void View_CreateView_WrapsIMGUIContentInUIToolkitElement()
        {
            Dbg.ServiceDebugView view = new TestServiceDebugView();

            UnityEngine.UIElements.VisualElement element = view.CreateView();

            Assert.IsNotNull(element, "ServiceDebugView 默认 CreateView 应返回可挂载的 UI Toolkit 视图");
        }

        #endregion

        #region 游戏内调试器接入 [IN-GAME DEBUGGER INTEGRATION]

        [Test]
        public void DebuggerService_RegisterServiceDebugView_RoundTrip()
        {
            // 显式注册 DebuggerService（组合根模式）+ 两阶段提交——Initialize 驱动 OnInit 后才可用
            GameServices.RegisterService(EServiceScopeKind.App, typeof(Dbg.IDebuggerService), new Dbg.DefaultDebuggerBackend());
            GameServices.Default.Initialize();
            Dbg.DebuggerService.WarmHandler();

            var view = new TestServiceDebugView();
            const string path = "UnitTest/Service Debug View";
            try
            {
                Dbg.DebuggerService.RegisterDebugView(path, view);

                Assert.AreSame(view, Dbg.DebuggerService.GetDebuggerWindow(path) is Dbg.IMGUIDebuggerWindow adapter ? adapter.View : null,
                    "注册后应能按路径取回经 IMGUI 适配器包装的同一视图");
                Assert.IsTrue(Dbg.DebuggerService.SelectDebuggerWindow(path), "应能选中注册的调试视图");
                Dbg.DebuggerWindowRegistry registry = Dbg.DebuggerService.WindowRegistry;
                Assert.IsNotNull(registry, "注册表应可经外观访问");
                Assert.AreSame(Dbg.DebuggerService.GetDebuggerWindow(path), registry.SelectedWindow, "选中后注册表当前窗口应为注册的视图");
            }
            finally
            {
                Assert.IsTrue(Dbg.DebuggerService.UnregisterDebuggerWindow(path), "解除注册应成功");
                Assert.IsNull(Dbg.DebuggerService.GetDebuggerWindow(path), "解除注册后不应再取到视图");
            }

            // 清理：注销服务，避免污染同域的后续测试
            Assert.IsTrue(
                GameServices.UnregisterService(EServiceScopeKind.App, typeof(Dbg.IDebuggerService)),
                "注销 DebuggerService 应成功");
            Assert.IsNull(GameServices.GetService<Dbg.IDebuggerService>(), "注销后不应再解析到服务");
        }

        [Test]
        public void DebuggerService_RegisterPanel_RoundTrip()
        {
            GameServices.RegisterService(EServiceScopeKind.App, typeof(Dbg.IDebuggerService), new Dbg.DefaultDebuggerBackend());
            GameServices.Default.Initialize();
            Dbg.DebuggerService.WarmHandler();

            const string path = "UnitTest/Builder Panel";
            try
            {
                Dbg.DebuggerService.RegisterPanel(path, builder => builder.AddLabel("Hello"));

                Dbg.IDebuggerWindow window = Dbg.DebuggerService.GetDebuggerWindow(path);
                Assert.IsInstanceOf<Dbg.DebugPanel>(window, "RegisterPanel 应注册 DebugPanel 窗口");
            }
            finally
            {
                Dbg.DebuggerService.UnregisterDebuggerWindow(path);
                GameServices.UnregisterService(EServiceScopeKind.App, typeof(Dbg.IDebuggerService));
            }
        }

        [Test]
        public void DebuggerService_UnregisterUnknownPath_ReturnsFalse()
        {
            GameServices.RegisterService(EServiceScopeKind.App, typeof(Dbg.IDebuggerService), new Dbg.DefaultDebuggerBackend());
            GameServices.Default.Initialize();
            Dbg.DebuggerService.WarmHandler();
            try
            {
                Assert.IsFalse(Dbg.DebuggerService.UnregisterDebuggerWindow("UnitTest/NotRegistered"),
                    "解除未注册路径应返回 false");
            }
            finally
            {
                GameServices.UnregisterService(EServiceScopeKind.App, typeof(Dbg.IDebuggerService));
            }
        }

        [Test]
        public void DebuggerService_Unregister_CallsWindowShutdown()
        {
            GameServices.RegisterService(EServiceScopeKind.App, typeof(Dbg.IDebuggerService), new Dbg.DefaultDebuggerBackend());
            GameServices.Default.Initialize();
            Dbg.DebuggerService.WarmHandler();
            var window = new TestWindow();
            const string path = "UnitTest/ShutdownContract";
            try
            {
                Dbg.DebuggerService.RegisterDebuggerWindow(path, window);
                Assert.IsTrue(window.Initialized, "注册时应调用 Initialize");
                Assert.IsFalse(window.ShuttedDown, "注册时不应调用 Shutdown");
            }
            finally
            {
                Assert.IsTrue(Dbg.DebuggerService.UnregisterDebuggerWindow(path), "解除注册应成功");
            }

            Assert.IsTrue(window.ShuttedDown, "解除注册时应调用 Shutdown");
            GameServices.UnregisterService(EServiceScopeKind.App, typeof(Dbg.IDebuggerService));
        }

        #region 服务调试面板发现 [PANEL DISCOVERY]

        [Test]
        public void DebuggerService_Panels_DiscoverAlreadyActivatedService()
        {
            var world = new ServiceWorld();
            try
            {
                var probe = new PanelRegistryProbe();
                world.Register(EServiceScopeKind.App, probe);
                world.Initialize();
                Assert.AreEqual(0, probe.RegisterCount, "调试器未注册时面板不应被登记");

                world.Register(EServiceScopeKind.App, typeof(Dbg.IDebuggerService), new Dbg.DefaultDebuggerBackend());
                Assert.IsTrue(world.TryGetService<Dbg.IDebuggerService>(out Dbg.IDebuggerService debugger),
                    "调试器服务应可解析");

                Assert.AreEqual(1, probe.RegisterCount, "调试器初始化应扫描并登记已激活服务的面板");
                Assert.IsNotNull(debugger.GetDebuggerWindow(probe.PanelPath), "面板应进入调试器窗口注册表");
            }
            finally
            {
                world.Dispose();
            }
        }

        [Test]
        public void DebuggerService_Panels_DiscoverServiceRegisteredAtRuntime()
        {
            var world = new ServiceWorld();
            try
            {
                world.Register(EServiceScopeKind.App, typeof(Dbg.IDebuggerService), new Dbg.DefaultDebuggerBackend());
                world.Initialize();
                Assert.IsTrue(world.TryGetService<Dbg.IDebuggerService>(out Dbg.IDebuggerService debugger),
                    "调试器服务应可解析");

                var probe = new PanelRegistryProbe();
                world.Register(EServiceScopeKind.App, probe);

                Assert.AreEqual(1, probe.RegisterCount, "运行期注册服务应经生命周期拦截器登记面板");
                Assert.IsNotNull(debugger.GetDebuggerWindow(probe.PanelPath), "运行期注册服务的面板应进入注册表");
            }
            finally
            {
                world.Dispose();
            }
        }

        [Test]
        public void DebuggerService_Panels_RegisterOnceForMultiContractService()
        {
            var world = new ServiceWorld();
            try
            {
                world.Register(EServiceScopeKind.App, typeof(Dbg.IDebuggerService), new Dbg.DefaultDebuggerBackend());
                world.Initialize();

                var probe = new PanelRegistryProbe();
                world.Register(EServiceScopeKind.App, typeof(PanelRegistryProbe), probe);
                world.Register(EServiceScopeKind.App, typeof(Dbg.IServiceDebuggerPanels), probe);

                Assert.AreEqual(1, probe.RegisterCount, "同一服务多契约注册只应登记一次面板");
            }
            finally
            {
                world.Dispose();
            }
        }

        [Test]
        public void DebuggerService_Panels_UnregisterWhenServiceUnregistered()
        {
            var world = new ServiceWorld();
            try
            {
                world.Register(EServiceScopeKind.App, typeof(Dbg.IDebuggerService), new Dbg.DefaultDebuggerBackend());
                world.Initialize();
                Assert.IsTrue(world.TryGetService<Dbg.IDebuggerService>(out Dbg.IDebuggerService debugger),
                    "调试器服务应可解析");

                var probe = new PanelRegistryProbe();
                world.Register(EServiceScopeKind.App, probe);

                Assert.IsTrue(world.Unregister(EServiceScopeKind.App, typeof(PanelRegistryProbe)),
                    "注销服务应成功");

                Assert.AreEqual(1, probe.UnregisterCount, "服务注销时应调用 UnregisterDebuggerPanels");
                Assert.IsNull(debugger.GetDebuggerWindow(probe.PanelPath), "服务注销后应移除其面板");
                Assert.IsTrue(probe.LastWindow.ShuttedDown, "解除注册应调用窗口 Shutdown");
            }
            finally
            {
                world.Dispose();
            }
        }

        #endregion

        #endregion
    }
}
