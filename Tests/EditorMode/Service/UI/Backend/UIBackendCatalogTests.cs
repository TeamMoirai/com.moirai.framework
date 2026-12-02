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

        [Test]
        public void Register_重复Id_抛出UIException()
        {
            UIBackendCatalog.Register("fake", s_FakeDescriptor, new FakeFactory());
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIBackendCatalog.Register("fake", s_FakeDescriptor, new FakeFactory()));
        }

        [Test]
        public void Register_空Id_抛出UIException()
        {
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIBackendCatalog.Register(string.Empty, s_FakeDescriptor, new FakeFactory()));
        }

        [Test]
        public void Register_空描述符_抛出UIException()
        {
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIBackendCatalog.Register("fake", null, new FakeFactory()));
        }

        [Test]
        public void Register_空工厂_抛出UIException()
        {
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIBackendCatalog.Register("fake", s_FakeDescriptor, null));
        }

        [Test]
        public void Resolve_缺少必需能力_返回BackendCapabilityMissing()
        {
            UIBackendCatalog.Register("fake", s_FakeDescriptor, new FakeFactory());

            var result = new UIBackendResolver().Resolve("fake", EUIBackendCapability.DragDrop);

            Assert.AreEqual(EUIErrorCode.BackendCapabilityMissing, result.ErrorCode);
            Assert.IsNull(result.Descriptor);
            Assert.IsNull(result.Factory);
            Assert.IsFalse(result.IsSuccess);
        }

        [Test]
        public void Resolve_未注册Id_返回BackendUnavailable()
        {
            var result = new UIBackendResolver().Resolve("missing", EUIBackendCapability.None);

            Assert.AreEqual(EUIErrorCode.BackendUnavailable, result.ErrorCode);
            Assert.IsNull(result.Descriptor);
            Assert.IsNull(result.Factory);
        }

        [Test]
        public void Resolve_空Id_返回InvalidRequest()
        {
            var result = new UIBackendResolver().Resolve(string.Empty, EUIBackendCapability.None);

            Assert.AreEqual(EUIErrorCode.InvalidRequest, result.ErrorCode);
        }

        [Test]
        public void Resolve_已注册且能力满足_返回描述符与工厂()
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

        [Test]
        public void Resolve_无必需能力_已注册即通过()
        {
            UIBackendCatalog.Register("fake", s_FakeDescriptor, new FakeFactory());

            var result = new UIBackendResolver().Resolve("fake", EUIBackendCapability.None);

            Assert.AreEqual(EUIErrorCode.None, result.ErrorCode);
        }

        [Test]
        public void TryGet_已注册_返回描述符与工厂()
        {
            var factory = new FakeFactory();
            UIBackendCatalog.Register("fake", s_FakeDescriptor, factory);

            var found = UIBackendCatalog.TryGet("fake", out var descriptor, out var outFactory);

            Assert.IsTrue(found);
            Assert.AreSame(s_FakeDescriptor, descriptor);
            Assert.AreSame(factory, outFactory);
        }

        [Test]
        public void TryGet_未注册_返回假()
        {
            var found = UIBackendCatalog.TryGet("missing", out var descriptor, out var factory);

            Assert.IsFalse(found);
            Assert.IsNull(descriptor);
            Assert.IsNull(factory);
        }

        [Test]
        public void ExportOrderedRegistrations_按初始化优先级升序_同档保持登记序()
        {
            UIBackendCatalog.Register("late", new UIBackendDescriptor("late", "Late", EUIBackendCapability.Window, 10, 0), new FakeFactory());
            UIBackendCatalog.Register("earlyB", new UIBackendDescriptor("earlyB", "EarlyB", EUIBackendCapability.Window, 0, 0), new FakeFactory());
            UIBackendCatalog.Register("earlyA", new UIBackendDescriptor("earlyA", "EarlyA", EUIBackendCapability.Window, 0, 0), new FakeFactory());

            var snapshot = new List<UIBackendCatalog.UIBackendRegistration>(4);
            var count = UIBackendCatalog.ExportOrderedRegistrations(snapshot);

            Assert.AreEqual(3, count);
            Assert.AreEqual(3, UIBackendCatalog.RegisteredCount);
            Assert.AreEqual("earlyB", snapshot[0].Id);
            Assert.AreEqual("earlyA", snapshot[1].Id);
            Assert.AreEqual("late", snapshot[2].Id);
        }

        [Test]
        public void ExportOrderedRegistrations_重置后为空()
        {
            UIBackendCatalog.Register("fake", s_FakeDescriptor, new FakeFactory());
            UIBackendCatalog.ResetForTests();

            var snapshot = new List<UIBackendCatalog.UIBackendRegistration>(4);
            var count = UIBackendCatalog.ExportOrderedRegistrations(snapshot);

            Assert.AreEqual(0, count);
            Assert.AreEqual(0, UIBackendCatalog.RegisteredCount);
        }

        [TestCase(EUIBackendCapability.None, EUIBackendCapability.None, ExpectedResult = true)]
        [TestCase(EUIBackendCapability.Window, EUIBackendCapability.None, ExpectedResult = true)]
        [TestCase(EUIBackendCapability.Window | EUIBackendCapability.Text, EUIBackendCapability.Text, ExpectedResult = true)]
        [TestCase(EUIBackendCapability.None, EUIBackendCapability.Window, ExpectedResult = false)]
        [TestCase(EUIBackendCapability.Window, EUIBackendCapability.Text, ExpectedResult = false)]
        public bool HasCapabilities_能力位检查(EUIBackendCapability actual, EUIBackendCapability required)
        {
            return UIBackendCatalog.HasCapabilities(actual, required);
        }
    }
}
