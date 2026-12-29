using System.Collections.Generic;
using Moirai.Atropos.Audio;
using NUnit.Framework;

namespace Service.Audio
{
    /// <summary>
    /// Shuffle 洗牌袋契约：一轮不重复、顺序收尾不误判、耗尽可重洗。
    /// </summary>
    public sealed class ShuffleIndexBagTests
    {
        [Test]
        public void FirstRound_CoversAllTracksOnce_WithoutRepeat()
        {
            var bag = new ShuffleIndexBag();
            var seen = new HashSet<int>();
            for (int i = 0; i < 5; i++)
            {
                Assert.IsTrue(seen.Add(bag.Next(5)), "第一轮不应重复下标");
            }

            Assert.AreEqual(0, bag.Remaining, "第一轮正好耗尽");
        }

        [Test]
        public void ExhaustedBag_LoopList_RefillsAndContinues()
        {
            var bag = new ShuffleIndexBag();
            for (int i = 0; i < 3; i++) bag.Next(3);

            Assert.AreEqual(0, bag.Remaining);

            // 轮长恒等于曲目数：重洗后弹出 1 首，剩 n-1
            int next = bag.Next(3);
            Assert.GreaterOrEqual(next, 0);
            Assert.Less(next, 3);
            Assert.AreEqual(2, bag.Remaining, "重洗并弹出后剩 n-1");
        }

        [Test]
        public void AcrossRounds_NeverRepeatsBackToBack()
        {
            // 回归锚点：旧 ShuffleBag<T> 在换手处把刚播过的那首留在可取区，n=2 时每换一次手必连点
            var bag = new ShuffleIndexBag();
            const int trackCount = 2;

            int prev = bag.Next(trackCount);
            for (int i = 1; i < 500; i++)
            {
                int cur = bag.Next(trackCount);
                Assert.AreNotEqual(prev, cur, $"第 {i} 手与上一手相同（换手连点）");
                prev = cur;
            }
        }

    }
}
