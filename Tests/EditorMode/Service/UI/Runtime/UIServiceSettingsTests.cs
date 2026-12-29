using System.Reflection;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.UI.UGUI;
using Moirai.Atropos.UI.UGUI.Binding;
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

        /// <summary>
        /// 原名：WithEnabledHandlers_UGUI配置_装配后端并提供默认标识
        /// </summary>
        [Test]
        public void WithEnabledHandlers_UguiSettings_RegistersBackendAndDefaultId()
        {
            var settings = CreateSettings(new UGUIBackendRegistration());

            var service = new UIServiceBuilder().WithSettings(settings).Build();

            Assert.IsNotNull(service);
            Assert.AreEqual(1, UIBackendCatalog.RegisteredCount);
            Assert.IsTrue(UIBackendCatalog.TryGet(UGUIBackendDescriptor.BACKEND_ID, out _, out _));
            service.ShutdownForTests();
        }

        /// <summary>
        /// 原名：WithEnabledHandlers_重复后端_抬UIException
        /// </summary>
        [Test]
        public void WithEnabledHandlers_DuplicateBackend_ThrowsUIException()
        {
            var settings = CreateSettings(new UGUIBackendRegistration(), new UGUIBackendRegistration());

            var exception = Assert.Throws<UIException>(() =>
                new UIServiceBuilder().WithSettings(settings));

            Assert.AreEqual(EUIErrorCode.InvalidRequest, exception.ErrorCode);
            Assert.AreEqual(0, UIBackendCatalog.RegisteredCount);
        }

        private static Moirai.Atropos.UI.Runtime.UIServiceSettings CreateSettings(params UIBackendRegistration[] handlers)
        {
            var settings = ScriptableObject.CreateInstance<Moirai.Atropos.UI.Runtime.UIServiceSettings>();
            settings.OverrideEnabledHandlersForTests(handlers);
            return settings;
        }
    }
}
