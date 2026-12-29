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

        /// <summary>
        /// 原名：Acquire_模态_记录持有者
        /// </summary>
        [Test]
        public void Acquire_Modal_RecordsHolder()
        {
            _lease.Acquire(new UIWindowHandle(1, 1), true);

            Assert.IsTrue(_lease.IsHeldBy(new UIWindowHandle(1, 1)));
            Assert.IsTrue(_lease.HasModalHolder);
        }

        /// <summary>
        /// 原名：Release_持有者_清空租约
        /// </summary>
        [Test]
        public void Release_Holder_ClearsLease()
        {
            _lease.Acquire(new UIWindowHandle(1, 1), true);

            Assert.IsTrue(_lease.Release(new UIWindowHandle(1, 1)));
            Assert.IsFalse(_lease.IsHeldBy(new UIWindowHandle(1, 1)));
            Assert.IsFalse(_lease.HasModalHolder);
        }

    }
}
