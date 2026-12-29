using Moirai.Atropos.ObjectPool;
using NUnit.Framework;

namespace Service.ObjectPool
{
    /// <summary>
    /// 分页槽位存储回归测试：分配/释放/有效性/容量增长。
    /// </summary>
    public sealed class PoolSlotStorageTests
    {
        #region 结构体 [STRUCTS]

        private struct TestSlot
        {
            public int Value;
        }

        #endregion

        #region 分配与释放 [ALLOC & FREE]

        [Test]
        public void Initialize_SlotCountIsZero()
        {
            PoolSlotStorage<TestSlot> storage = default;
            storage.Initialize();

            Assert.AreEqual(0, storage.SlotCount);
            Assert.IsFalse(storage.IsValidIndex(0));
        }

        [Test]
        public void AllocSlot_OverPageSize_CreatesSecondPage()
        {
            PoolSlotStorage<TestSlot> storage = default;
            storage.Initialize();

            int lastOfFirstPage = -1;
            for (int i = 0; i < 128; i++)
            {
                lastOfFirstPage = storage.AllocSlot();
            }

            Assert.AreEqual(127, lastOfFirstPage);
            Assert.AreEqual(128, storage.SlotCount);

            int firstOfSecondPage = storage.AllocSlot();

            Assert.AreEqual(128, firstOfSecondPage);
            Assert.AreEqual(256, storage.SlotCount);
            Assert.IsTrue(storage.IsValidIndex(128));
            Assert.IsFalse(storage.IsValidIndex(256));
        }

        [Test]
        public void FreeSlot_ThenAllocSlot_ReusesIndex()
        {
            PoolSlotStorage<TestSlot> storage = default;
            storage.Initialize();

            int a = storage.AllocSlot();
            int b = storage.AllocSlot();
            storage.FreeSlot(b);

            int reused = storage.AllocSlot();

            Assert.AreEqual(b, reused);
            Assert.AreEqual(a, a);
        }

        [Test]
        public void ReturnStorage_ClearsCapacity()
        {
            PoolSlotStorage<TestSlot> storage = default;
            storage.Initialize();
            storage.AllocSlot();
            storage.AllocSlot();

            storage.ReturnStorage();

            Assert.AreEqual(0, storage.SlotCount);
            Assert.IsFalse(storage.IsValidIndex(0));
        }

        #endregion
    }
}
