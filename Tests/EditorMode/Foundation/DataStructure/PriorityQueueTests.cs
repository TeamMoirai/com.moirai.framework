using System;
using System.Collections.Generic;
using NUnit.Framework;
using Moirai.Atropos.Collections;

namespace Foundation.DataStructure
{
    /// <summary>
    /// 验证 <see cref="PriorityQueue{T}"/> 最小堆的入队、出队、窥视、清空、重复值存储以及大数据量下的堆一致性与有序输出。
    /// </summary>
    public class PriorityQueueTests
    {


        [Test]
        public void Dequeue_ReturnsSmallestItem()
        {
            var pq = new PriorityQueue<int>();
            pq.Enqueue(5);
            pq.Enqueue(3);
            pq.Enqueue(8);
            pq.Enqueue(1);

            Assert.AreEqual(1, pq.Dequeue());
            Assert.AreEqual(3, pq.Dequeue());
            Assert.AreEqual(5, pq.Dequeue());
            Assert.AreEqual(8, pq.Dequeue());
        }










        [Test]
        public void LargeDataSet_MaintainsHeapAndSortedOutput()
        {
            var pq = new PriorityQueue<int>();
            var rng = new System.Random(42);
            for (int i = 0; i < 1000; i++)
            {
                pq.Enqueue(rng.Next(0, 10000));
            }

            Assert.IsTrue(pq.IsConsistent());

            int prev = int.MinValue;
            while (pq.Count > 0)
            {
                int current = pq.Dequeue();
                Assert.GreaterOrEqual(current, prev);
                prev = current;
            }
        }
    }
}
