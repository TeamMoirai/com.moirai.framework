using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Tests.EditorMode.Window
{
    public sealed class UIInteractionLeaseTests
    {
        [SetUp]
        public void SetUp()
        {
            var lease = new UIInteractionLease();
            lease.ResetForTests();
            _lease = lease;
        }

        private UIInteractionLease _lease;

        [Test]
        public void Acquire_模态_记录持有者()
        {
            _lease.Acquire(new UIWindowHandle(1, 1), true);

            Assert.IsTrue(_lease.IsHeldBy(new UIWindowHandle(1, 1)));
            Assert.IsTrue(_lease.HasModalHolder);
        }

        [Test]
        public void Acquire_第二个模态_取代持有者()
        {
            _lease.Acquire(new UIWindowHandle(1, 1), true);
            _lease.Acquire(new UIWindowHandle(2, 1), true);

            Assert.IsTrue(_lease.IsHeldBy(new UIWindowHandle(2, 1)));
            Assert.IsFalse(_lease.IsHeldBy(new UIWindowHandle(1, 1)));
        }

        [Test]
        public void Acquire_非模态_模态在持时不取代持有者()
        {
            _lease.Acquire(new UIWindowHandle(1, 1), true);
            _lease.Acquire(new UIWindowHandle(2, 1), false);

            Assert.IsTrue(_lease.IsHeldBy(new UIWindowHandle(1, 1)));
        }

        [Test]
        public void Acquire_非模态_空闲时记录持有者()
        {
            _lease.Acquire(new UIWindowHandle(2, 1), false);

            Assert.IsTrue(_lease.IsHeldBy(new UIWindowHandle(2, 1)));
            Assert.IsFalse(_lease.HasModalHolder);
        }

        [Test]
        public void Release_非持有者_拒绝()
        {
            _lease.Acquire(new UIWindowHandle(1, 1), true);

            Assert.IsFalse(_lease.Release(new UIWindowHandle(2, 1)));
            Assert.IsTrue(_lease.IsHeldBy(new UIWindowHandle(1, 1)));
        }

        [Test]
        public void Release_持有者_清空租约()
        {
            _lease.Acquire(new UIWindowHandle(1, 1), true);

            Assert.IsTrue(_lease.Release(new UIWindowHandle(1, 1)));
            Assert.IsFalse(_lease.IsHeldBy(new UIWindowHandle(1, 1)));
            Assert.IsFalse(_lease.HasModalHolder);
        }

        [Test]
        public void Release_空租约_拒绝()
        {
            Assert.IsFalse(_lease.Release(new UIWindowHandle(1, 1)));
        }
    }
}
