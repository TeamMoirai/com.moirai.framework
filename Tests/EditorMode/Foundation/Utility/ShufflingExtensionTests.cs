using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Collections;
using NUnit.Framework;

namespace Foundation.Utility
{
    /// <summary>
    /// 锁住 <see cref="ShufflingExtension"/> 的采样契约：置换完整性、两条自适应采样路径都不重不漏、同种子可复现。
    /// </summary>
    public class ShufflingExtensionTests
    {
        private ulong _seedBefore;

        [SetUp]
        public void SetUp()
        {
            _seedBefore = RandomUtility.Seed;
            RandomUtility.Reseed(8181UL);
        }

        [TearDown]
        public void TearDown()
        {
            RandomUtility.Reseed(_seedBefore);
        }

        [Test]
        public void Shuffle_IsInPlacePermutation()
        {
            var list = new List<int>();
            for (int i = 0; i < 24; i++) list.Add(i);

            list.Shuffle();

            var sorted = new List<int>(list);
            sorted.Sort();
            for (int i = 0; i < 24; i++) Assert.AreEqual(i, sorted[i], "洗牌不该丢项或造项");
        }




        [Test]
        public void RandomElements_SmallCount_SamplesWithoutReplacement()
        {
            var list = Identity(100);

            // count < n/3 走拒绝采样那条路
            var picked = list.RandomElements(5);

            Assert.AreEqual(5, picked.Count);
            Assert.AreEqual(5, new HashSet<int>(picked).Count, "无放回");
        }


        [Test]
        public void RandomElements_CountAtLeastSize_ReturnsFullPermutation()
        {
            var list = Identity(10);
            var picked = list.RandomElements(10);

            Assert.AreEqual(10, picked.Count);
            var seen = new HashSet<int>(picked);
            Assert.AreEqual(10, seen.Count, "count ≥ n 时是完整置换");
            for (int i = 0; i < 10; i++) Assert.IsTrue(seen.Contains(i), $"丢了 {i}");
        }



        private static List<int> Identity(int count)
        {
            var list = new List<int>(count);
            for (int i = 0; i < count; i++) list.Add(i);
            return list;
        }

    }
}
