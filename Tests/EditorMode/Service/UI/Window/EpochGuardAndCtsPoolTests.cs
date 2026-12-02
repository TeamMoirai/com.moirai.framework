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
        [Test]
        public void 代次守卫_被接管后旧快照失配()
        {
            var guard = new UIWindowEpochGuard(null);
            var epoch = guard.BeginTransition();

            Assert.IsTrue(guard.IsCurrent(epoch));
            guard.Invalidate();
            Assert.IsFalse(guard.IsCurrent(epoch));
        }

        [Test]
        public void 代次守卫_等待者归零触发掐断回调()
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

        [Test]
        public void 代次守卫_调用方取消自动撤离等待者()
        {
            var cut = 0;
            var guard = new UIWindowEpochGuard(() => cut++);
            guard.JoinWaiter();
            using (var cts = new CancellationTokenSource())
            {
                guard.RegisterCallerCancel(cts.Token);
                cts.Cancel();
            }

            Assert.AreEqual(0, guard.WaiterCount);
            Assert.AreEqual(1, cut);
        }

        [Test]
        public void 代次守卫_结算清零并解除取消登记()
        {
            var cut = 0;
            var guard = new UIWindowEpochGuard(() => cut++);
            guard.JoinWaiter();
            using (var cts = new CancellationTokenSource())
            {
                guard.RegisterCallerCancel(cts.Token);
                guard.SettleWaiters();
                cts.Cancel();
            }

            Assert.AreEqual(0, guard.WaiterCount);
            Assert.AreEqual(0, cut, "结算后取消登记应已解除，不得再触发撤离。");
        }

        [Test]
        public void CTS池_已取消源归还后重新租出为干净源()
        {
            CtsPool.ResetForTests();
            var lease = CtsPool.Rent();
            lease.Source.Cancel();
            CtsPool.Return(lease);

            var reused = CtsPool.Rent();
            Assert.IsFalse(reused.Source.IsCancellationRequested, "已取消源不得复用，必须换新。");
            CtsPool.Return(reused);
        }

        [Test]
        public void CTS池_活源归还后解除计时()
        {
            CtsPool.ResetForTests();
            var lease = CtsPool.Rent();
            lease.Source.CancelAfter(60000);
            CtsPool.Return(lease);

            var reused = CtsPool.Rent();
            Assert.IsFalse(reused.Source.IsCancellationRequested);
            CtsPool.Return(reused);
        }
    }
}
