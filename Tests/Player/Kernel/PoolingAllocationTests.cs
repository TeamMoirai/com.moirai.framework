using System;
using Moirai.Atropos.Pooling;
using NUnit.Framework;
using Testing;

namespace Service.Kernel
{
    /// <summary>
    /// 版本化对象池 / 数组池热路径 0-GC：预热后的对象借还、数组借还不得产生托管分配。
    /// </summary>
    [TestFixture]
    [Category("Performance")]
    public sealed class PoolingAllocationTests
    {
        private sealed class Item { }

        private static readonly Func<Item> s_Factory = static () => new Item();
        private static ObjectPool<Item> s_ObjectPool;
        private static ArrayPool<byte> s_ArrayPool;
        private static Action s_ObjectCycle;
        private static Action s_ArrayCycle;

        [SetUp]
        public void SetUp()
        {
            s_ObjectPool = new ObjectPool<Item>(s_Factory, capacity: 4);
            s_ObjectCycle = () =>
            {
                PoolLease<Item> lease = s_ObjectPool.Acquire();
                lease.Release();
            };

            s_ArrayPool = new ArrayPool<byte>(maxArrayLength: 1024, maxPerBucket: 8);
            byte[] buffer = s_ArrayPool.Rent(256);
            s_ArrayPool.Return(buffer);
            s_ArrayCycle = () =>
            {
                byte[] rented = s_ArrayPool.Rent(256);
                s_ArrayPool.Return(rented);
            };
        }

        [TearDown]
        public void TearDown()
        {
            s_ObjectPool?.Dispose();
            s_ArrayPool?.Dispose();
            s_ObjectPool = null;
            s_ArrayPool = null;
            s_ObjectCycle = null;
            s_ArrayCycle = null;
        }

        [Test]
        public void ObjectPool_AcquireRelease_AfterWarmup_AllocatesZeroBytes()
        {
            for (int i = 0; i < 64; i++) s_ObjectCycle();

            AllocationCapture.MeasureManaged("pool-object-cycle", 10_000, s_ObjectCycle,
                allocs => Assert.AreEqual(0, allocs, "对象池预热后借还循环不得产生托管分配"));
        }

        [Test]
        public void ArrayPool_RentReturn_AfterWarmup_AllocatesZeroBytes()
        {
            for (int i = 0; i < 64; i++) s_ArrayCycle();

            AllocationCapture.MeasureManaged("pool-array-cycle", 10_000, s_ArrayCycle,
                allocs => Assert.AreEqual(0, allocs, "数组池预热后借还循环不得产生托管分配"));
        }
    }
}
