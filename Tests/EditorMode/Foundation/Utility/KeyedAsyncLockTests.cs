using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Foundation.Utility
{
    /// <summary>
    /// <see cref="KeyedAsyncLock"/> 单元测试：同 key 串行（FIFO）、不同 key 并发、取消等待不影响持有者、租约幂等。
    /// </summary>
    public class KeyedAsyncLockTests
    {
        [Test]
        public void Acquire_WithoutContention_CompletesSynchronously_AndReleaseRemovesEntry()
        {
            var gate = new KeyedAsyncLock();

            KeyedLockLease lease = gate.AcquireAsync(1L).Result;
            Assert.AreEqual(1, gate.ActiveKeyCount, "持有中的 key 应计为活跃");
            Assert.AreEqual(0, gate.WaitingCount);

            lease.Dispose();
            Assert.AreEqual(0, gate.ActiveKeyCount, "释放后 key 条目应被清理");
        }

        [UnityTest]
        public IEnumerator Acquire_SameKey_SerializesInFifoOrder() => AsyncTestSupport.WaitForTask(async () =>
        {
            var gate = new KeyedAsyncLock();
            var order = new List<int>();

            KeyedLockLease first = await gate.AcquireAsync(1L);
            UniTask second = AcquireAndRecordAsync(gate, 1L, order, 2);
            UniTask third = AcquireAndRecordAsync(gate, 1L, order, 3);

            await UniTask.Yield();
            Assert.AreEqual(0, order.Count, "持锁未释放前等待者不得进入");
            Assert.AreEqual(2, gate.WaitingCount, "两个并发等待者应全部排队");

            first.Dispose();
            await second;
            await third;

            CollectionAssert.AreEqual(new[] { 2, 3 }, order, "同 key 的等待者按 FIFO 顺序获得锁");
            Assert.AreEqual(0, gate.WaitingCount);
            Assert.AreEqual(0, gate.ActiveKeyCount);
        });

        [UnityTest]
        public IEnumerator Acquire_DifferentKeys_DoesNotBlock() => AsyncTestSupport.WaitForTask(async () =>
        {
            var gate = new KeyedAsyncLock();

            using (KeyedLockLease a = await gate.AcquireAsync(1L))
            using (KeyedLockLease b = await gate.AcquireAsync(2L))
            {
                Assert.AreEqual(2, gate.ActiveKeyCount, "不同 key 应可并发持有");
                Assert.AreEqual(0, gate.WaitingCount);
            }

            Assert.AreEqual(0, gate.ActiveKeyCount);
        });

        [UnityTest]
        public IEnumerator CancelWaiter_DoesNotAffectHolder_AndNextWaiterProceeds() => AsyncTestSupport.WaitForTask(async () =>
        {
            var gate = new KeyedAsyncLock();
            var cts = new CancellationTokenSource();

            KeyedLockLease held = await gate.AcquireAsync(1L);
            UniTask waiting = gate.AcquireAsync(1L, cts.Token).AsUniTask();

            await UniTask.Yield();
            cts.Cancel();

            bool canceled = false;
            try
            {
                await waiting;
            }
            catch (System.OperationCanceledException)
            {
                canceled = true;
            }

            Assert.IsTrue(canceled, "取消等待应抛出取消异常");
            Assert.AreEqual(1, gate.ActiveKeyCount, "取消等待不得影响当前持有者");

            held.Dispose();
            using (KeyedLockLease again = await gate.AcquireAsync(1L))
            {
                Assert.AreEqual(1, gate.ActiveKeyCount, "取消的等待者不阻塞后续等待者获得锁");
            }
        });

        [UnityTest]
        public IEnumerator StaleLease_Dispose_DoesNotReleaseNewHolder() => AsyncTestSupport.WaitForTask(async () =>
        {
            var gate = new KeyedAsyncLock();

            KeyedLockLease stale = await gate.AcquireAsync(9L);
            stale.Dispose();

            KeyedLockLease current = await gate.AcquireAsync(9L);
            stale.Dispose();
            stale.Dispose();

            Assert.AreEqual(1, gate.ActiveKeyCount, "陈旧租约重复释放不得释放后来者持有的锁");

            current.Dispose();
            Assert.AreEqual(0, gate.ActiveKeyCount);
        });

        private static async UniTask AcquireAndRecordAsync(KeyedAsyncLock gate, long key, List<int> order, int tag)
        {
            using (KeyedLockLease lease = await gate.AcquireAsync(key))
            {
                order.Add(tag);
            }
        }
    }
}
