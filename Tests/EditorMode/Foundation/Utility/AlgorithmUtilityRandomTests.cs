using System;
using System.Collections.Generic;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.Utility
{
    /// <summary>
    /// 锁住 <see cref="AlgorithmUtility"/> 随机面的行为契约：位数区间无空集死循环、long 版不越界且上下界口径与 int 版一致、每 tick 取数不重复。
    /// </summary>
    public class AlgorithmUtilityRandomTests
    {
        private ulong _seedBefore;

        [SetUp]
        public void SetUp()
        {
            _seedBefore = RandomUtility.Seed;
            RandomUtility.Reseed(20260922UL);
        }

        [TearDown]
        public void TearDown()
        {
            RandomUtility.Reseed(_seedBefore);
        }

        [Test]
        public void RandomRange_ByLength_WithDisjointDigitCap_ThrowsInsteadOfSpinning()
        {
            // 旧实现：1 位数字（0..9）永远进不了 [100,200]，那个 do-while 出不来
            Assert.Throws<ArgumentException>(() => AlgorithmUtility.RandomRange(1, 100, 200));
        }


        [Test]
        public void RandomRange_ByLength_RespectsBothDigitCapAndInterval()
        {
            var seen = new HashSet<int>();
            for (int i = 0; i < 5000; i++)
            {
                int v = AlgorithmUtility.RandomRange(2, 0, 9999);
                Assert.GreaterOrEqual(v, 0);
                Assert.LessOrEqual(v, 99, "两位能表达的最大值是 99");
                seen.Add(v);
            }

            Assert.Greater(seen.Count, 80, "应铺满两位数取值域而不是反复给同几个值");
        }



        [Test]
        public void RandomRange_Long_NeverEscapesTheInterval()
        {
            // 旧实现把可能为负的 NextBytes 结果按比例缩放，能给出低于 minValue 的值
            for (int i = 0; i < 5000; i++)
            {
                long v = AlgorithmUtility.RandomRange(-1000L, 1000L);
                Assert.GreaterOrEqual(v, -1000L);
                Assert.Less(v, 1000L, "上界口径已统一为不含");
            }
        }








    }
}
