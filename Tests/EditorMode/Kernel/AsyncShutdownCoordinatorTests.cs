using System;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Kernel
{
    /// <summary>
    /// 异步关闭协作者测试：关闭中拒绝新操作、令牌随关停取消、排空等待与超时预算语义。
    /// </summary>
    public class AsyncShutdownCoordinatorTests
    {
        [Test]
        public void BeginOperation_ShutdownAlreadyRequested_Throws()
        {
            var coordinator = new AsyncShutdownCoordinator();
            coordinator.RequestShutdown();

            Assert.Throws<GameException>(() => coordinator.BeginOperation("SaveBlock"));
        }

        [Test]
        public void BeginOperation_BeforeShutdown_ScopeTracksInFlightCount()
        {
            var coordinator = new AsyncShutdownCoordinator();

            using (coordinator.BeginOperation("SaveBlock"))
            {
                Assert.AreEqual(1, coordinator.InFlightCount, "登记中的操作计入在途数");
            }

            Assert.AreEqual(0, coordinator.InFlightCount, "释放后在途数归零");
        }

        [UnityTest]
        public IEnumerator WaitDrainAsync_DrainedWithinBudget_ReturnsTrue() => AsyncTestSupport.WaitForTask(async () =>
        {
            var coordinator = new AsyncShutdownCoordinator();
            var scope = coordinator.BeginOperation("LongWrite");
            coordinator.RequestShutdown();

            // 模拟在途完成
            UniTask<bool> drain = coordinator.WaitDrainAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
            scope.Dispose();

            Assert.IsTrue(await drain, "预算内排空应返回 true");
        });

        [UnityTest]
        public IEnumerator WaitDrainAsync_Timeout_ReturnsFalse() => AsyncTestSupport.WaitForTask(async () =>
        {
            var coordinator = new AsyncShutdownCoordinator();
            var scope = coordinator.BeginOperation("StuckWrite");
            coordinator.RequestShutdown();

            bool drained = await coordinator.WaitDrainAsync(TimeSpan.FromMilliseconds(30), CancellationToken.None);
            scope.Dispose();

            Assert.IsFalse(drained, "超时应返回 false 而不是死等");
        });

        [Test]
        public void RequestShutdown_CancelsTokenAndIsIdempotent()
        {
            var coordinator = new AsyncShutdownCoordinator();
            Assert.IsFalse(coordinator.IsShutdownRequested);

            coordinator.RequestShutdown();
            coordinator.RequestShutdown();

            Assert.IsTrue(coordinator.IsShutdownRequested);
            Assert.IsTrue(coordinator.Token.IsCancellationRequested, "请求关闭即取消服务令牌");
        }
    }
}
