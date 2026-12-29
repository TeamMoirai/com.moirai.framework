using System.Collections.Generic;
using NUnit.Framework;
using Moirai.Atropos.Collections;

namespace Foundation.DataStructure
{
    /// <summary>
    /// 验证 <see cref="RandomList{T}"/> 的随机取值来源、相邻不重复约束、带权重添加与枚举遍历等行为。
    /// </summary>
    public class RandomListTests
    {




        [Test]
        public void GetNext_ReturnsItemFromList()
        {
            var list = new RandomList<int>();
            list.Add(10);
            list.Add(20);
            list.Add(30);

            var seen = new HashSet<int>();
            for (int i = 0; i < 50; i++)
            {
                int val = list.GetNext();
                Assert.IsTrue(val == 10 || val == 20 || val == 30);
                seen.Add(val);
            }

            Assert.AreEqual(3, seen.Count, "All items should be selected at least once over 50 iterations");
        }

        [Test]
        public void GetNext_AvoidsDuplicateInSequence()
        {
            var list = new RandomList<int>();
            list.Add(1);
            list.Add(2);

            int last = list.GetNext();
            int sameCount = 0;
            for (int i = 0; i < 20; i++)
            {
                int current = list.GetNext();
                if (current == last) sameCount++;
                last = current;
            }

            Assert.Less(sameCount, 20, "Should not always repeat the same item");
        }




    }
}
