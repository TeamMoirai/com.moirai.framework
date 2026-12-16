using System.Reflection;
using Moirai.Atropos;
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

        [Test]
        public void WithEnabledHandlers_UGUI配置_装配后端并提供默认标识()
        {
            var settings = CreateSettings(new UGUIBackendRegistration());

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
        public void WithEnabledHandlers_重复后端_抬UIException()
        {
            var settings = CreateSettings(new UGUIBackendRegistration(), new UGUIBackendRegistration());

            var exception = Assert.Throws<UIException>(() =>
                new UIServiceBuilder().WithSettings(settings));

            Assert.AreEqual(EUIErrorCode.InvalidRequest, exception.ErrorCode);
            Assert.AreEqual(0, UIBackendCatalog.RegisteredCount);
        }

        [Test]
        public void UGUIBackendRegistration_配置自带集合落地器()
        {
            Assert.IsInstanceOf<UGUICollectionBindDispatcher>(
                new UGUIBackendRegistration().CreateCollectionDispatcher());
        }

        [Test]
        public void UILayer_默认UI层_可被测试覆盖()
        {
            var settings = ScriptableObject.CreateInstance<Moirai.Atropos.UI.Runtime.UIServiceSettings>();

            Assert.AreEqual(5, settings.UILayer);
            settings.OverrideUILayerForTests(7);
            Assert.AreEqual(7, settings.UILayer);
        }

        [Test]
        public void Instance_框架配置加载_返回非空()
        {
            var settings = Moirai.Atropos.UI.Runtime.UIServiceSettings.Instance;

            Assert.IsNotNull(settings);
            Assert.IsNotNull(settings.EnabledHandlers);
        }

        [Test]
        public void Settings_框架配置元数据_与内置服务一致()
        {
            var type = typeof(Moirai.Atropos.UI.Runtime.UIServiceSettings);
            var attribute = type.GetCustomAttribute<FrameworkSettingAttribute>();

            Assert.IsTrue(typeof(FrameworkSettings<Moirai.Atropos.UI.Runtime.UIServiceSettings>).IsAssignableFrom(type));
            Assert.IsNotNull(attribute);
            Assert.AreEqual("[服务]UI设置", attribute.Title);
            Assert.AreEqual(-470, attribute.Order);
        }

        private static Moirai.Atropos.UI.Runtime.UIServiceSettings CreateSettings(params UIBackendRegistration[] handlers)
        {
            var settings = ScriptableObject.CreateInstance<Moirai.Atropos.UI.Runtime.UIServiceSettings>();
            settings.OverrideEnabledHandlersForTests(handlers);
            return settings;
        }
    }
}
