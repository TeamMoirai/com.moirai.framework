using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.ConfigTable;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace Service.Kernel
{
    /// <summary>
    /// 门面 App 作用域验收（方案 W7.9.2）：同名覆盖下门面仍读 App 实例；门面按接口契约解析；UI 懒装配注册双契约。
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
            // 非 static 懒装配宿主（W7.4.4）：WarmHandler 触发按配置装配并注册双契约，
            // 不经门面取用（OnInit 会拉起 UI 后端，EditMode 需组合根免闸入口 W7.4.6）
            UIServiceHost.WarmHandler();

            Assert.IsNotNull(GameServices.GetService<IUIService>(),
                "IUIService 消费契约已注册");
            Assert.IsNotNull(GameServices.GetService<UIService>(),
                "UIService 具体兼容契约已注册（W7.4.4 双契约）");
        }
    }
}
