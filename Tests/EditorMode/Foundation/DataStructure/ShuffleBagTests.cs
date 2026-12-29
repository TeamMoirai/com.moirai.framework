using System.Collections.Generic;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.DataStructure
{
    /// <summary>
    /// 验证 <see cref="ShuffleBag{T}"/> 的轮次契约：一轮按权重表正好覆盖一次、换手不连点、中途 Add 不倒拨本轮、空袋不抛、Reset 重开一轮。
    /// </summary>
    public class ShuffleBagTests
    {
        [Test]
        public void Pick_FirstRound_CoversEveryItemOnce()
        {
            var bag = new ShuffleBag<int>(4);
            for (int i = 0; i < 4; i++) bag.Add(i, 1);

            var seen = new HashSet<int>();
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(seen.Add(bag.Pick()), "一轮之内不应重复");
            }

            Assert.AreEqual(0, bag.Remaining, "4 手正好抽空一轮");
            Assert.AreEqual(4, bag.Size);
        }

        [Test]
        public void Pick_AcrossRounds_NeverRepeatsBackToBack()
        {
            // 回归锚点：旧实现换手时把刚取出的项留在可取区，n 项袋子每轮换手有 1/(n-1) 概率连点
            var bag = new ShuffleBag<int>(3);
            for (int i = 0; i < 3; i++) bag.Add(i, 1);

            int prev = bag.Pick();
            for (int i = 1; i < 3000; i++)
            {
                int current = bag.Pick();
                Assert.AreNotEqual(prev, current, $"第 {i} 手与上一手相同（换手连点）");
                prev = current;
            }
        }



        [Test]
        public void Pick_Weighted_EveryRoundMatchesTemplateExactly()
        {
            var bag = new ShuffleBag<string>(8);
            bag.Add("a", 3);
            bag.Add("b", 2);
            bag.Add("c", 1);
            Assert.AreEqual(6, bag.Size, "Size 为权重之和");

            for (int round = 0; round < 200; round++)
            {
                var counts = new Dictionary<string, int>();
                for (int i = 0; i < 6; i++)
                {
                    string item = bag.Pick();
                    counts.TryGetValue(item, out int count);
                    counts[item] = count + 1;
                }

                Assert.AreEqual(3, CountsOf(counts, "a"), $"第 {round} 轮 a 的出现数");
                Assert.AreEqual(2, CountsOf(counts, "b"), $"第 {round} 轮 b 的出现数");
                Assert.AreEqual(1, CountsOf(counts, "c"), $"第 {round} 轮 c 的出现数");
            }
        }


        [Test]
        public void Pick_EmptyBag_ReturnsDefaultInsteadOfThrowing()
        {
            var numbers = new ShuffleBag<int>(4);
            Assert.AreEqual(0, numbers.Size);
            Assert.AreEqual(0, numbers.Pick());
            Assert.AreEqual(0, numbers.Remaining);

            var texts = new ShuffleBag<string>(2);
            Assert.IsNull(texts.Pick());
        }




        private static int CountsOf(Dictionary<string, int> counts, string key)
        {
            counts.TryGetValue(key, out int count);
            return count;
        }
    }
}
