using System.Threading;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Tests.EditorMode.Window
{
    /// <summary>
    /// 移植旧框架优势的回归：过渡代次守卫与 CTS 池化。
    /// </summary>
    public sealed class EpochGuardAndCtsPoolTests
    {
        /// <summary>
        /// 原名：代次守卫_被接管后旧快照失配
        /// </summary>
        [Test]
        public void EpochGuard_AfterTakeover_OldSnapshotStale()
        {
            var guard = new UIWindowEpochGuard(null);
            var epoch = guard.BeginTransition();

            Assert.IsTrue(guard.IsCurrent(epoch));
            guard.Invalidate();
            Assert.IsFalse(guard.IsCurrent(epoch));
        }

        /// <summary>
        /// 原名：代次守卫_等待者归零触发掐断回调
        /// </summary>
        [Test]
        public void EpochGuard_WaiterCountReachesZero_TriggersCutCallback()
        {
            var cut = 0;
            var guard = new UIWindowEpochGuard(() => cut++);
            guard.JoinWaiter();
            guard.JoinWaiter();

            guard.LeaveWaiter();
            Assert.AreEqual(0, cut);
            guard.LeaveWaiter();
            Assert.AreEqual(1, cut);
            guard.LeaveWaiter();
            Assert.AreEqual(1, cut, "下溢地板：多余撤离不得重复触发。");
        }

        /// <summary>
        /// 原名：CTS池_已取消源归还后重新租出为干净源
        /// </summary>
        [Test]
        public void CtsPool_CancelledSourceReturned_RentsFreshSource()
        {
            CtsPool.ResetForTests();
            var lease = CtsPool.Rent();
            lease.Source.Cancel();
            CtsPool.Return(lease);

            var reused = CtsPool.Rent();
            Assert.IsFalse(reused.Source.IsCancellationRequested, "已取消源不得复用，必须换新。");
            CtsPool.Return(reused);
        }

    }
}
