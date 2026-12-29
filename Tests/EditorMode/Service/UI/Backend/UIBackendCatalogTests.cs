using System.Collections.Generic;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Tests.EditorMode.Backend
{
    public sealed class UIBackendCatalogTests
    {
        private static readonly IUIBackendDescriptor s_FakeDescriptor =
            new UIBackendDescriptor("fake", "Fake", EUIBackendCapability.Window, 0, 0);

        private sealed class FakeFactory : IUIBackendFactory
        {
            public IUIBackend Create() => throw new System.NotSupportedException();
        }

        [SetUp]
        public void SetUp()
        {
            UIBackendCatalog.ResetForTests();
        }

        /// <summary>
        /// 原名：Register_重复Id_抛出UIException
        /// </summary>
        [Test]
        public void Register_DuplicateId_ThrowsUIException()
        {
            UIBackendCatalog.Register("fake", s_FakeDescriptor, new FakeFactory());
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIBackendCatalog.Register("fake", s_FakeDescriptor, new FakeFactory()));
        }

        /// <summary>
        /// 原名：Resolve_缺少必需能力_返回BackendCapabilityMissing
        /// </summary>
        [Test]
        public void Resolve_MissingRequiredCapability_ReturnsBackendCapabilityMissing()
        {
            UIBackendCatalog.Register("fake", s_FakeDescriptor, new FakeFactory());

            var result = new UIBackendResolver().Resolve("fake", EUIBackendCapability.DragDrop);

            Assert.AreEqual(EUIErrorCode.BackendCapabilityMissing, result.ErrorCode);
            Assert.IsNull(result.Descriptor);
            Assert.IsNull(result.Factory);
            Assert.IsFalse(result.IsSuccess);
        }

        /// <summary>
        /// 原名：Resolve_未注册Id_返回BackendUnavailable
        /// </summary>
        [Test]
        public void Resolve_UnregisteredId_ReturnsBackendUnavailable()
        {
            var result = new UIBackendResolver().Resolve("missing", EUIBackendCapability.None);

            Assert.AreEqual(EUIErrorCode.BackendUnavailable, result.ErrorCode);
            Assert.IsNull(result.Descriptor);
            Assert.IsNull(result.Factory);
        }

        /// <summary>
        /// 原名：Resolve_已注册且能力满足_返回描述符与工厂
        /// </summary>
        [Test]
        public void Resolve_RegisteredWithCapabilities_ReturnsDescriptorAndFactory()
        {
            var descriptor = new UIBackendDescriptor("fake", "Fake",
                EUIBackendCapability.Window | EUIBackendCapability.Text, 0, 0);
            var factory = new FakeFactory();
            UIBackendCatalog.Register("fake", descriptor, factory);

            var result = new UIBackendResolver().Resolve("fake", EUIBackendCapability.Text);

            Assert.AreEqual(EUIErrorCode.None, result.ErrorCode);
            Assert.AreSame(descriptor, result.Descriptor);
            Assert.AreSame(factory, result.Factory);
            Assert.IsTrue(result.IsSuccess);
        }

    }
}
