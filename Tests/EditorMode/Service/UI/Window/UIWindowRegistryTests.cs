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

        /// <summary>
        /// 原名：Register_重复窗口类型_抛出UIException
        /// </summary>
        [Test]
        public void Register_DuplicateWindowType_ThrowsUIException()
        {
            UIWindowRegistry.Register(typeof(ProbeWindow), CreateDescriptor(), () => new ProbeWindow());

            Assert.Throws<Moirai.Atropos.UI.Contracts.UIException>(() =>
                UIWindowRegistry.Register(typeof(ProbeWindow), CreateDescriptor(), () => new ProbeWindow()));
        }

        /// <summary>
        /// 原名：TryCreate_已注册_创建窗口并应用描述符
        /// </summary>
        [Test]
        public void TryCreate_Registered_CreatesWindowAndAppliesDescriptor()
        {
            var descriptor = new UIWindowDescriptor((int)EUILayer.Popup, true, false, (byte)EUIModal.Modal, 5f);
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

        /// <summary>
        /// 原名：TryCreate_按描述符解析模态档
        /// </summary>
        [TestCase((byte)EUIModal.Inherit, (int)EUILayer.UI, ExpectedResult = true)]
        [TestCase((byte)EUIModal.NonModal, (int)EUILayer.UI, ExpectedResult = false)]
        public bool TryCreate_DescriptorModal_ResolvesModalFlag(byte modal, int windowLayer)
        {
            var descriptor = new UIWindowDescriptor(windowLayer, false, false, modal, 0f);
            UIWindowRegistry.Register(typeof(ProbeWindow), descriptor, () => new ProbeWindow());
            UIWindowRegistry.TryCreate(typeof(ProbeWindow), descriptor, out var window);

            return window.IsModal;
        }

        private static UIWindowDescriptor CreateDescriptor()
        {
            return new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0f);
        }

        private sealed class ProbeWindow : UIWindow
        {
        }
    }
}
