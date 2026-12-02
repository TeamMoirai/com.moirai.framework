using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// 迁移准备回归：m_EnabledHandlers 驱动后端注入启用。
    /// </summary>
    public sealed class UIServiceSettingsTests
    {
        [SetUp]
        public void SetUp()
        {
            UIBackendCatalog.ResetForTests();
        }

        [Test]
        public void WithEnabledHandlers_UGUI配置_装配后端并提供默认标识()
        {
            var settings = CreateSettings(new UGUIBackendHandler());

            var service = new UIServiceBuilder().WithSettings(settings).Build();

            Assert.IsNotNull(service);
            Assert.AreEqual(1, UIBackendCatalog.RegisteredCount);
            Assert.IsTrue(UIBackendCatalog.TryGet(UGUIBackendDescriptor.BACKEND_ID, out _, out _));
            service.ShutdownForTests();
        }

        [Test]
        public void WithEnabledHandlers_空清单_抬UIException()
        {
            var settings = CreateSettings();

            var exception = Assert.Throws<UIException>(() =>
                new UIServiceBuilder().WithSettings(settings));

            Assert.AreEqual(EUIErrorCode.InvalidRequest, exception.ErrorCode);
        }

        [Test]
        public void WithEnabledHandlers_空槽位_抬UIException()
        {
            var settings = CreateSettings(null);

            var exception = Assert.Throws<UIException>(() =>
                new UIServiceBuilder().WithSettings(settings));

            Assert.AreEqual(EUIErrorCode.InvalidRequest, exception.ErrorCode);
        }

        [Test]
        public void WithEnabledHandlers_重复后端_只装配一次()
        {
            var settings = CreateSettings(new UGUIBackendHandler(), new UGUIBackendHandler());

            var service = new UIServiceBuilder().WithSettings(settings).Build();

            Assert.AreEqual(1, UIBackendCatalog.RegisteredCount);
            service.ShutdownForTests();
        }

        [Test]
        public void Instance_缺资产时回退代码默认_不为空()
        {
            Moirai.Atropos.UI.Runtime.UIServiceSettings.ResetForTests();
            var settings = Moirai.Atropos.UI.Runtime.UIServiceSettings.Instance;

            Assert.IsNotNull(settings);
            Assert.AreEqual(1, settings.EnabledHandlers.Count);
            Assert.IsInstanceOf<UGUIBackendHandler>(settings.EnabledHandlers[0]);
        }

        private static Moirai.Atropos.UI.Runtime.UIServiceSettings CreateSettings(params UIBackendHandler[] handlers)
        {
            var settings = ScriptableObject.CreateInstance<Moirai.Atropos.UI.Runtime.UIServiceSettings>();
            settings.OverrideEnabledHandlersForTests(handlers);
            return settings;
        }
    }
}
