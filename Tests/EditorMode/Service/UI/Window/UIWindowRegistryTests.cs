using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Tests.EditorMode.Window
{
    public sealed class UIWindowRegistryTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
        }

        [Test]
        public void Register_重复窗口类型_抛出UIException()
        {
            UIWindowRegistry.Register(typeof(ProbeWindow), CreateDescriptor(), () => new ProbeWindow());

            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIWindowRegistry.Register(typeof(ProbeWindow), CreateDescriptor(), () => new ProbeWindow()));
        }

        [Test]
        public void Register_空类型_抛出UIException()
        {
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIWindowRegistry.Register(null, CreateDescriptor(), () => new ProbeWindow()));
        }

        [Test]
        public void Register_空工厂_抛出UIException()
        {
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIWindowRegistry.Register(typeof(ProbeWindow), CreateDescriptor(), null));
        }

        [Test]
        public void Register_非UIWindow派生类型_抛出UIException()
        {
            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIWindowRegistry.Register(typeof(object), CreateDescriptor(), () => null));
        }

        [Test]
        public void TryCreate_已注册_创建窗口并应用描述符()
        {
            var descriptor = new UIWindowDescriptor((int)EUILayer.Popup, true, false, (byte)EUIModal.Modal, 3, 5f);
            UIWindowRegistry.Register(typeof(ProbeWindow), descriptor, () => new ProbeWindow());

            var created = UIWindowRegistry.TryCreate(typeof(ProbeWindow), descriptor, out var window);

            Assert.IsTrue(created);
            Assert.IsNotNull(window);
            Assert.AreEqual(descriptor.WindowLayer, window.WindowLayer);
            Assert.AreEqual(descriptor.FromResources, window.FromResources);
            Assert.AreEqual(descriptor.FullScreen, window.FullScreen);
            Assert.AreEqual(nameof(ProbeWindow), window.WindowId);
            Assert.IsTrue(window.Handle.IsValid);
            Assert.IsNotNull(window.Runtime);
            Assert.AreEqual(EUIWindowState.Loading, window.Runtime.State);
        }

        [Test]
        public void TryCreate_两次创建_句柄互不相同()
        {
            UIWindowRegistry.Register(typeof(ProbeWindow), CreateDescriptor(), () => new ProbeWindow());

            UIWindowRegistry.TryCreate(typeof(ProbeWindow), CreateDescriptor(), out var first);
            UIWindowRegistry.TryCreate(typeof(ProbeWindow), CreateDescriptor(), out var second);

            Assert.AreNotEqual(first.Handle, second.Handle);
            Assert.Less(first.Handle.Generation, second.Handle.Generation);
        }

        [Test]
        public void TryCreate_未注册_返回假()
        {
            var created = UIWindowRegistry.TryCreate(typeof(ProbeWindow), CreateDescriptor(), out var window);

            Assert.IsFalse(created);
            Assert.IsNull(window);
        }

        [Test]
        public void TryCreate_空类型_返回假()
        {
            var created = UIWindowRegistry.TryCreate(null, CreateDescriptor(), out var window);

            Assert.IsFalse(created);
            Assert.IsNull(window);
        }

        [TestCase((byte)EUIModal.Inherit, (int)EUILayer.UI, ExpectedResult = true)]
        [TestCase((byte)EUIModal.Inherit, (int)EUILayer.Bottom, ExpectedResult = false)]
        [TestCase((byte)EUIModal.Modal, (int)EUILayer.Bottom, ExpectedResult = true)]
        [TestCase((byte)EUIModal.NonModal, (int)EUILayer.UI, ExpectedResult = false)]
        public bool TryCreate_按描述符解析模态档(byte modal, int windowLayer)
        {
            var descriptor = new UIWindowDescriptor(windowLayer, false, false, modal, 10, 0f);
            UIWindowRegistry.Register(typeof(ProbeWindow), descriptor, () => new ProbeWindow());
            UIWindowRegistry.TryCreate(typeof(ProbeWindow), descriptor, out var window);

            return window.IsModal;
        }

        private static UIWindowDescriptor CreateDescriptor()
        {
            return new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, 0f);
        }

        private sealed class ProbeWindow : UIWindow
        {
        }
    }
}
