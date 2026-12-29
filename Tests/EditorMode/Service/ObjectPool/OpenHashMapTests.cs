using Moirai.Atropos.ObjectPool;
using NUnit.Framework;

namespace Service.ObjectPool
{
    /// <summary>
    /// 内核三张开放寻址哈希表回归测试：增删改查/容量增长/清空/释放。
    /// </summary>
    public sealed class OpenHashMapTests
    {
        #region OpenHashMap<TKey> [GENERIC MAP]

        [Test]
        public void GenericMap_AddThenTryGetValue_RoundTrips()
        {
            OpenHashMap<(int, string)> map = new OpenHashMap<(int, string)>(8);
            (int, string) key = (1, "a");

            map.AddOrUpdate(key, 42);

            Assert.IsTrue(map.TryGetValue(key, out int value));
            Assert.AreEqual(42, value);
            Assert.AreEqual(1, map.Count);
        }

        [Test]
        public void GenericMap_ManyEntries_GrowsAndKeepsAll()
        {
            OpenHashMap<(int, int)> map = new OpenHashMap<(int, int)>(8);
            const int count = 500;

            for (int i = 0; i < count; i++)
            {
                map.AddOrUpdate((i, i), i * 10);
            }

            Assert.AreEqual(count, map.Count);
            for (int i = 0; i < count; i++)
            {
                Assert.IsTrue(map.TryGetValue((i, i), out int value), "missing key " + i);
                Assert.AreEqual(i * 10, value);
            }
        }

        #endregion

        #region StringOpenHashMap [STRING MAP]

        [Test]
        public void StringMap_NullKey_IsSafeNoOp()
        {
            StringOpenHashMap map = new StringOpenHashMap(8);

            Assert.DoesNotThrow(() => map.AddOrUpdate(null, 1));
            Assert.IsFalse(map.TryGetValue(null, out int value));
            Assert.AreEqual(-1, value);
            Assert.IsFalse(map.ContainsKey(null));
            Assert.IsFalse(map.Remove(null));
            Assert.AreEqual(0, map.Count);
        }

        #endregion

        #region ReferenceOpenHashMap [REFERENCE MAP]

        [Test]
        public void ReferenceMap_ReferenceIdentity_NotValueEquality()
        {
            ReferenceOpenHashMap map = new ReferenceOpenHashMap(8);
            object a = new string("same".ToCharArray());
            object b = new string("same".ToCharArray());
            map.AddOrUpdate(a, 1);

            Assert.IsTrue(map.TryGetValue(a, out int value));
            Assert.AreEqual(1, value);
            Assert.IsFalse(map.TryGetValue(b, out _), "equal-but-distinct references must not match");
        }

        #endregion

        #region Dispose 后写入 [DISPOSED WRITES]

        [Test]
        public void GenericMap_AddOrUpdateAfterDispose_IsSafeNoOp()
        {
            OpenHashMap<(int, string)> map = new OpenHashMap<(int, string)>(8);
            (int, string) key = (1, "a");
            map.AddOrUpdate(key, 1);
            map.Dispose();

            Assert.DoesNotThrow(() => map.AddOrUpdate(key, 2));
            Assert.IsFalse(map.TryGetValue(key, out _));
            Assert.AreEqual(0, map.Count);
        }

        #endregion
    }
}
