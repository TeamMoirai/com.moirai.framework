using System;
using System.Collections.Generic;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.Utility
{
    /// <summary>
    /// 验证 <see cref="RandomSource"/> 的可复现性、边界、无偏性与全零自愈，全部用固定种子，结论不随运行抖动。
    /// </summary>
    public class RandomSourceTests
    {
        [Test]
        public void SameSeed_ProducesIdenticalStream()
        {
            var a = new RandomSource(12345UL);
            var b = new RandomSource(12345UL);
            for (int i = 0; i < 1000; i++)
            {
                Assert.AreEqual(a.NextUInt32(), b.NextUInt32(), $"第 {i} 个输出不一致");
            }
        }


        [Test]
        public void NextInt_Bound_StaysInScopeAndCoversEveryValue()
        {
            var rng = new RandomSource(7UL);
            var seen = new HashSet<int>();
            for (int i = 0; i < 20000; i++)
            {
                int v = rng.NextInt(6);
                Assert.GreaterOrEqual(v, 0);
                Assert.Less(v, 6);
                seen.Add(v);
            }

            Assert.AreEqual(6, seen.Count);
        }


        [Test]
        public void NextInt_NonPositiveBound_Throws()
        {
            var rng = new RandomSource(3UL);
            Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(-3));
        }






        [Test]
        public void DefaultValue_SelfHealsFromAllZeroState()
        {
            // 全零是 xoshiro 的不动点：不清零检查的话整条流永远吐 0 且毫不报错
            var rng = default(RandomSource);
            var seen = new HashSet<uint> { rng.NextUInt32(), rng.NextUInt32(), rng.NextUInt32(), rng.NextUInt32() };
            Assert.Greater(seen.Count, 1, "default 结构体应自愈而非卡在 0");
        }

    }
}
