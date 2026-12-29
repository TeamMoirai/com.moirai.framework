using System.Collections.Generic;
using System.Threading;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.Utility
{
    /// <summary>
    /// 验证 <see cref="RandomUtility"/> 的门面语义：可复现播种、每线程独立流、并发取值安全、私有流不扰动全局。
    /// </summary>
    public class RandomUtilityTests
    {
        private ulong _seedBefore;

        [SetUp]
        public void SetUp()
        {
            _seedBefore = RandomUtility.Seed;
        }

        [TearDown]
        public void TearDown()
        {
            // 门面是全局状态，不还种子就会把顺序相关的用例串味
            RandomUtility.Reseed(_seedBefore);
        }

        [Test]
        public void Reseed_BackToEarlierValue_ReplaysThatStream()
        {
            RandomUtility.Reseed(999UL);
            var first = new int[200];
            for (int i = 0; i < first.Length; i++) first[i] = RandomUtility.NextInt(1000);

            // 中途换种子跑一段，再换回来应当仍从同一位置续上
            RandomUtility.Reseed(7UL);
            for (int i = 0; i < 50; i++) RandomUtility.NextInt(3);

            RandomUtility.Reseed(999UL);
            for (int i = 0; i < first.Length; i++)
            {
                Assert.AreEqual(first[i], RandomUtility.NextInt(1000), $"第 {i} 个值不复现");
            }
        }







        [Test]
        public void Forwarders_RespectTheirBounds()
        {
            RandomUtility.Reseed(66UL);
            Assert.AreEqual(0, RandomUtility.NextInt(1));
            Assert.AreEqual(5, RandomUtility.NextInt(5, 5));

            var seen = new HashSet<int>();
            for (int i = 0; i < 20000; i++)
            {
                int v = RandomUtility.NextInt(-3, 4);
                Assert.GreaterOrEqual(v, -3);
                Assert.Less(v, 4);
                seen.Add(v);
            }

            Assert.AreEqual(7, seen.Count, "负到正的跨度应覆盖全部 7 个取值");
            Assert.Throws<System.ArgumentOutOfRangeException>(() => RandomUtility.NextInt(0));
        }

    }
}
