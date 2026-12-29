using Moirai.Atropos.UI;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.UI.UGUI;
using NUnit.Framework;
using UnityEngine;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// UI 服务门面：装配优先级与按配置构建的回归。
    /// </summary>
    /// <remarks>门面工厂为 internal 测试接缝：只验装配决策，不拉起后端。</remarks>
    public sealed class UIServiceFacadeTests
    {
        [TearDown]
        public void TearDown()
        {
            GameServices.Shutdown();
            UIBackendCatalog.ResetForTests();
        }

        /// <summary>
        /// 原名：Build_UGUI配置_按配置装配后端
        /// </summary>
        [Test]
        public void Build_UguiSettings_AssemblesBackendFromSettings()
        {
            UIBackendCatalog.ResetForTests();
            var settings = CreateSettings(new UIBackendRegistration[] { new UGUIBackendRegistration() });

            var service = new UIServiceBuilder().WithSettings(settings).Build();

            Assert.IsNotNull(service);
            Assert.AreEqual(1, UIBackendCatalog.RegisteredCount);
            Assert.IsTrue(UIBackendCatalog.TryGet(UGUIBackendDescriptor.BACKEND_ID, out _, out _));
            service.ShutdownForTests();
        }

        /// <summary>
        /// 原名：GetHandlerFromSettings_已注册契约服务_复用实例
        /// </summary>
        [Test]
        public void GetHandlerFromSettings_RegisteredService_ReusesInstance()
        {
            GameServices.Shutdown();
            UIBackendCatalog.ResetForTests();
            var injected = new UIServiceBuilder().WithBackend(new UGUIBackendFactory()).Build();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(IUIService), injected);

            var resolved = UIBackendAssembly.Resolve();

            Assert.AreSame(injected, resolved);
            Assert.AreEqual(0, UIBackendCatalog.RegisteredCount);
            injected.ShutdownForTests();
        }

        private static UIServiceSettings CreateSettings(UIBackendRegistration[] handlers)
        {
            var settings = ScriptableObject.CreateInstance<UIServiceSettings>();
            settings.OverrideEnabledHandlersForTests(handlers);
            return settings;
        }
    }
}
