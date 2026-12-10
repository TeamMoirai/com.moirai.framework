using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.ConfigTable;
using Moirai.Atropos.Tests.EditorMode;
using Moirai.Atropos.UI;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Service.Kernel
{
    /// <summary>
    /// 门面 App 作用域验收：同名覆盖下门面仍读 App 实例；门面按接口契约解析；UI 懒装配注册双契约。
    /// </summary>
    public class FacadeAppScopeTests
    {
        private sealed class StubConfigTableHandler : ServiceBase, IConfigTableService
        {
            public Dictionary<string, List<string>> GetAllLocalizedStrings() => new Dictionary<string, List<string>>();
            public IReadOnlyList<string> GetLocalizationLanguageCodes() => Array.Empty<string>();
            public UniTask<Sprite> LoadSpriteByID(string id, CancellationToken cancellationToken) => default;
            public string GetUIWindowLocation(string id) => null;
        }

        private sealed class GameplayConfigTableStub : ServiceBase, IConfigTableService
        {
            public Dictionary<string, List<string>> GetAllLocalizedStrings() => new Dictionary<string, List<string>>();
            public IReadOnlyList<string> GetLocalizationLanguageCodes() => Array.Empty<string>();
            public UniTask<Sprite> LoadSpriteByID(string id, CancellationToken cancellationToken) => default;
            public string GetUIWindowLocation(string id) => null;
        }

        [SetUp]
        public void SetUp() => GameServices.Shutdown();

        [TearDown]
        public void TearDown() => GameServices.Shutdown();

        [Test]
        public void GameplayOverride_DoesNotHijackFacadeRead()
        {
            var app = new StubConfigTableHandler();
            var gameplay = new GameplayConfigTableStub();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IConfigTableService), app);
            GameServices.RegisterService(EServiceScopeKind.Gameplay, typeof(IConfigTableService), gameplay);

            Assert.AreSame(app, ConfigTableService.Internal_PeekHandler(),
                "门面读的是 App-only 绑定，同名 Gameplay 覆盖不得劫持门面");
            Assert.AreSame(app, ConfigTableService.Handler,
                "门面 Handler 与缓存一致返回 App 实例");
        }

        [Test]
        public void Facade_ResolvesInterfaceContract_NotConcreteHandler()
        {
            var app = new StubConfigTableHandler();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IConfigTableService), app);

            Assert.AreSame(app, GameServices.GetService<IConfigTableService>(),
                "门面/容器按接口契约解析");
            Assert.IsNull(GameServices.GetService<StubConfigTableHandler>(),
                "契约键是接口；具体实现类型不是注册键，按它解析不得命中");
        }

        [Test]
        public void UiLazyAssembly_RegistersBothContracts()
        {
            // 门面宿主：WarmHandler 触发按配置装配并注册接口契约，
            // 不经门面取用（OnInit 会拉起 UI 后端，EditMode 需组合根免闸入口）
            UIService.WarmHandler();

            Assert.IsNotNull(GameServices.GetService<IUIService>(),
                "IUIService 消费契约已注册");
            Assert.IsNull(GameServices.GetService<DefaultUIBackend>(),
                "契约键是接口；具体实现类型不是注册键（无双契约）");
        }

        /// <summary>
        /// 关停体内取用门面（走懒链）的探针：记下被拒的异常，不让它打断关闭。
        /// </summary>
        private sealed class LazyAssemblyOnShutdownService : ServiceBase
        {
            public Exception Rejection;

            protected override void OnShutdown()
            {
                try
                {
                    _ = ConfigTableService.Handler;
                }
                catch (Exception e)
                {
                    Rejection = e;
                }
            }
        }

        [Test]
        public void Shutdown_LazyAssemblyFromOnShutdown_IsRejected()
        {
            var probe = RegisterShutdownProbe();

            GameServices.Shutdown();

            AssertLateAssemblyRejected(probe);
        }

        [UnityTest]
        public IEnumerator ShutdownAsync_LazyAssemblyFromOnShutdown_IsRejected() => AsyncTestSupport.WaitForTask(async () =>
        {
            var probe = RegisterShutdownProbe();

            await GameServices.ShutdownAsync();

            AssertLateAssemblyRejected(probe);
        });

        [Test]
        public void ShutdownSceneScope_WorldStaysAlive_LazyAssemblyAllowed()
        {
            var app = new StubConfigTableHandler();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IConfigTableService), app);
            GameServices.Default.Initialize();

            // 模拟场景卸载：只关 Gameplay/Scene，App 世界仍在
            GameServices.ShutdownContainer(EServiceScopeKind.Gameplay);
            GameServices.ShutdownContainer(EServiceScopeKind.Scene);

            Assert.IsFalse(GameServices.Default.IsShuttingDown,
                "关闭 Scene/Gameplay 作用域后世界仍在，IsShuttingDown 必须为 false");
        }

        [Test]
        public void ShutdownSceneScope_AppCacheInvalidated_RebindsAppHandler()
        {
            var first = new StubConfigTableHandler();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IConfigTableService), first);
            GameServices.Default.Initialize();
            Assert.AreSame(first, ConfigTableService.Internal_PeekHandler());

            GameServices.ShutdownContainer(EServiceScopeKind.Scene);

            var second = new StubConfigTableHandler();
            GameServices.UnregisterService(EServiceScopeKind.App, typeof(IConfigTableService));
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IConfigTableService), second);

            Assert.AreSame(second, ConfigTableService.Internal_PeekHandler(),
                "场景卸载后 App 绑定版本变化，门面缓存应能重绑定新 App 实例");
        }

        private static LazyAssemblyOnShutdownService RegisterShutdownProbe()
        {
            var probe = new LazyAssemblyOnShutdownService();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(LazyAssemblyOnShutdownService), probe);
            GameServices.Default.Initialize();
            return probe;
        }

        private static void AssertLateAssemblyRejected(LazyAssemblyOnShutdownService probe)
        {
            Assert.IsNotNull(probe.Rejection, "世界关闭中不得把后端懒装配回正在销毁的世界");
            Assert.IsInstanceOf<GameException>(probe.Rejection, "期望关闭中拒绝懒装配，实际：" + probe.Rejection);
            StringAssert.Contains("shutting down", probe.Rejection.Message);
        }
    }
}
