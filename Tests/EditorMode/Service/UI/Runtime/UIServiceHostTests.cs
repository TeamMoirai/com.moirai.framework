using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.UI.UGUI;
using NUnit.Framework;
using UnityEngine;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// UI 服务懒加载宿主：配置装配与预注入优先的回归。
    /// </summary>
    public sealed class UIServiceHostTests
    {
        [TearDown]
        public void TearDown()
        {
            GameServices.Shutdown();
            UIBackendCatalog.ResetForTests();
        }

        [Test]
        public void CreateFromSettings_UGUI配置_按配置装配后端()
        {
            UIBackendCatalog.ResetForTests();
            var settings = CreateSettings(new UIBackendHandler[] { new UGUIBackendHandler() });

            var service = UIServiceHost.CreateFromSettings(settings);

            Assert.IsNotNull(service);
            Assert.AreEqual(1, UIBackendCatalog.RegisteredCount);
            Assert.IsTrue(UIBackendCatalog.TryGet(UGUIBackendDescriptor.BACKEND_ID, out _, out _));
            service.ShutdownForTests();
        }

        [Test]
        public void GetHandlerFromSettings_已注册具体服务_复用实例()
        {
            GameServices.Shutdown();
            UIBackendCatalog.ResetForTests();
            var injected = new UIServiceBuilder().WithBackend(new UGUIBackendFactory()).Build();
            GameServices.RegisterService(EServiceScopeKind.App, injected);

            var resolved = UIServiceHost.GetHandlerFromSettings();

            Assert.AreSame(injected, resolved);
            Assert.AreEqual(0, UIBackendCatalog.RegisteredCount);
            injected.ShutdownForTests();
        }

        [Test]
        public void GetHandlerFromSettings_已注入契约服务_不按配置构建()
        {
            GameServices.Shutdown();
            UIBackendCatalog.ResetForTests();
            var saved = UIServiceHost.Internal_PeekHandler();
            var injected = new UIServiceBuilder().WithBackend(new UGUIBackendFactory()).Build();

            try
            {
                UIServiceHost.Service = injected;

                Assert.AreSame(injected, UIServiceHost.GetHandlerFromSettings());
                Assert.AreEqual(0, UIBackendCatalog.RegisteredCount);
            }
            finally
            {
                UIServiceHost.Internal_UseHandler(saved);
                injected.ShutdownForTests();
            }
        }

        private static UIServiceSettings CreateSettings(UIBackendHandler[] handlers)
        {
            var settings = ScriptableObject.CreateInstance<UIServiceSettings>();
            settings.OverrideEnabledHandlersForTests(handlers);
            return settings;
        }
    }
}
