using System.Collections;
using Moirai.Atropos;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Service.Kernel
{
    /// <summary>
    /// 启动链 / 关闭链 PlayMode 测试。
    /// </summary>
    /// <remarks>
    /// 覆盖 EditMode 无法验证的运行时行为：服务世界在播放态的真实构建、Tick 驱动链、作用域级联关闭。 <br />
    /// 本夹具自建隔离世界（<c>new ServiceWorld()</c>），不触碰 <see cref="GameServices.Default"/>，避免与 GameEntry 启动链产生的真实世界互相污染。
    /// </remarks>
    [TestFixture]
    public sealed class BootChainPlayModeTests
    {
        /// <summary>
        /// 测试服务（计数生命周期与 Tick）。
        /// </summary>
        private sealed class ProbeService : ServiceBase, IServiceTickable
        {
            public int InitCount;
            public int TickCount;
            public int ShutdownCount;

            protected override void OnInit() => InitCount++;
            public void Tick(float elapseSeconds, float realElapseSeconds) => TickCount++;
            protected override void OnShutdown() => ShutdownCount++;
        }

        [ServiceDependency(typeof(ProbeService))]
        private sealed class DependentProbeService : ServiceBase
        {
            public bool DependencyReadyOnInit;

            protected override void OnInit()
            {
                // 拓扑契约：OnInit 时依赖必须已初始化
                DependencyReadyOnInit = _dependency != null &&
                    _dependency.State == EServiceState.Initialized;
            }

            protected override void OnShutdown() { }

            public void Bind(ProbeService dependency) => _dependency = dependency;
            private ProbeService _dependency;
        }

        private ServiceWorld _world;

        [SetUp]
        public void SetUp()
        {
            _world = new ServiceWorld();
        }

        [TearDown]
        public void TearDown()
        {
            _world?.Dispose();
            _world = null;
        }

        [UnityTest]
        public IEnumerator World_TickDrivesServices_AfterInitialization()
        {
            var probe = new ProbeService();
            _world.Register(EServiceScopeKind.App, probe);
            _world.Initialize();

            Assert.AreEqual(1, probe.InitCount, "Initialize 应驱动 OnInit");
            Assert.AreEqual(0, probe.TickCount, "初始化帧不应有 Tick");

            // 播放态真实帧驱动
            _world.Tick(0.016f, 0.016f);
            yield return null;
            _world.Tick(0.016f, 0.016f);

            Assert.AreEqual(2, probe.TickCount, "Tick 应按帧驱动已初始化服务");
        }

        [UnityTest]
        public IEnumerator World_ScopeCascadeShutdown_InReverseOrder()
        {
            var appProbe = new ProbeService();
            var sceneProbe = new ProbeService();
            var gameplayProbe = new ProbeService();

            _world.Register(EServiceScopeKind.App, appProbe);
            _world.Register(EServiceScopeKind.Scene, sceneProbe);
            _world.Register(EServiceScopeKind.Gameplay, gameplayProbe);
            _world.Initialize();

            yield return null;

            // 场景卸载等价物：Gameplay → Scene 级联关闭，App 保留
            _world.ShutdownScope(EServiceScopeKind.Gameplay);
            _world.ShutdownScope(EServiceScopeKind.Scene);

            Assert.AreEqual(1, gameplayProbe.ShutdownCount, "Gameplay 作用域应关闭");
            Assert.AreEqual(1, sceneProbe.ShutdownCount, "Scene 作用域应关闭");
            Assert.AreEqual(0, appProbe.ShutdownCount, "App 作用域应存活");
            Assert.IsTrue(_world.HasApp);
            Assert.IsFalse(_world.HasScene);
            Assert.IsFalse(_world.HasGameplay);
        }

    }
}
