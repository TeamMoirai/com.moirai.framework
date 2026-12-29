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




    }
}
