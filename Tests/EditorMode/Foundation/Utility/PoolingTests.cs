using System;
using Moirai.Atropos.Pooling;
using NUnit.Framework;

namespace Foundation.Utility
{
    /// <summary>
    /// 版本化对象池与数组池单元测试：租约幂等、陈旧租约失效、预热/裁剪回调、诊断快照。
    /// </summary>
    public class PoolingTests
    {
        private sealed class Item
        {
            public int Value;
        }

        [Test]
        public void ObjectPool_AcquireRelease_ReusesInstance_AndTracksCounts()
        {
            int created = 0;
            var pool = new ObjectPool<Item>(() =>
            {
                created++;
                return new Item();
            });

            PoolLease<Item> lease = pool.Acquire();
            Item item = lease.Value;

            Assert.IsTrue(lease.IsValid);
            Assert.AreEqual(1, pool.ActiveCount);
            Assert.AreEqual(1, pool.AcquireCount);
            Assert.AreEqual(1, pool.CreatedCount);

            lease.Dispose();
            Assert.IsFalse(lease.IsValid);
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreEqual(1, pool.FreeCount);
            Assert.AreEqual(1, pool.ReleaseCount);

            PoolLease<Item> second = pool.Acquire();
            Assert.AreSame(item, second.Value, "归还后再次借出应复用同一对象");
            Assert.AreEqual(1, created);
            Assert.AreEqual(1, pool.PeakActiveCount);

            second.Dispose();
            pool.Dispose();
        }

        [Test]
        public void ObjectPool_StaleLease_AfterClear_IsInvalid_AndDoubleReleaseReturnsFalse()
        {
            var pool = new ObjectPool<Item>(() => new Item());

            PoolLease<Item> lease = pool.Acquire();
            Assert.IsTrue(lease.Release());
            Assert.IsFalse(lease.Release(), "重复释放应返回 false");

            PoolLease<Item> leased = pool.Acquire();
            pool.Clear();

            Assert.IsFalse(leased.IsValid, "Clear 后旧租约应失效");
            Assert.IsNull(leased.Value);
            Assert.IsFalse(leased.Release(), "陈旧租约释放应返回 false");
        }

        [Test]
        public void ObjectPool_PrewarmAndTrim_InvokeDestroyCallback()
        {
            int created = 0;
            int destroyed = 0;
            var pool = new ObjectPool<Item>(
                () =>
                {
                    created++;
                    return new Item();
                },
                maxFree: 8,
                onDestroy: _ => destroyed++);

            pool.Prewarm(3);
            Assert.AreEqual(3, pool.FreeCount);
            Assert.AreEqual(3, created);

            pool.Trim(1);
            Assert.AreEqual(1, pool.FreeCount);
            Assert.AreEqual(2, destroyed);

            pool.Dispose();
            Assert.AreEqual(3, destroyed);
        }

        [Test]
        public void PoolDiagnostics_ReportsActivePools_AndDropsDisposedPools()
        {
            PoolDiagnostics.Clear();
            var pool = new ObjectPool<Item>(() => new Item());
            PoolLease<Item> lease = pool.Acquire();

            PoolSnapshot[] snapshots = PoolDiagnostics.GetSnapshot();
            Assert.AreEqual(1, snapshots.Length);
            Assert.AreEqual(typeof(ObjectPool<Item>).FullName, snapshots[0].PoolType);
            Assert.AreEqual(1, snapshots[0].ActiveCount);

            lease.Dispose();
            pool.Dispose();

            Assert.IsEmpty(PoolDiagnostics.GetSnapshot(), "已释放的池不应出现在诊断快照里");
        }

        [Test]
        public void ArrayPool_RentReturn_ReusesBucketedArray()
        {
            var pool = new ArrayPool<int>(maxArrayLength: 1024, maxPerBucket: 2);

            int[] rented = pool.Rent(10);
            Assert.AreEqual(16, rented.Length, "按 2 的幂分桶");
            Assert.AreEqual(0, pool.CachedCount);

            pool.Return(rented);
            Assert.AreEqual(1, pool.CachedCount);

            int[] again = pool.Rent(9);
            Assert.AreSame(rented, again, "同桶归还的数组应被复用");

            pool.Clear();
            Assert.AreEqual(0, pool.CachedCount);
            pool.Dispose();
        }

        [Test]
        public void Pools_Factories_CreateUsablePools()
        {
            ObjectPool<Item> pool = Pools.CreateObjectPool(() => new Item());
            using (PoolLease<Item> lease = pool.Acquire())
            {
                Assert.IsTrue(lease.IsValid);
            }
            pool.Dispose();

            ArrayPool<int> arrayPool = Pools.CreateArrayPool<int>();
            int[] array = arrayPool.Rent(4);
            Assert.AreEqual(4, array.Length);
            arrayPool.Dispose();
        }
    }
}
