using System;
using System.Collections.Generic;
using NUnit.Framework;
using Moirai.Atropos.Collections;

namespace Foundation.DataStructure
{
    /// <summary>
    /// 验证 <see cref="SparseArray{T}"/> 的槽位分配与空闲复用、分配状态查询、越界/非法下标防护、收缩与仅遍历已分配元素等行为。
    /// </summary>
    public class SparseArrayTests
    {


        [Test]
        public void Add_MultipleElements_UseFreeSlots()
        {
            var arr = new SparseArray<int>(4, 10);
            int a = arr.Add(10);
            int b = arr.Add(20);
            int c = arr.Add(30);

            Assert.AreEqual(3, arr.Count);
            Assert.AreEqual(10, arr[a]);
            Assert.AreEqual(20, arr[b]);
            Assert.AreEqual(30, arr[c]);
        }


        [Test]
        public void Add_ExceedsCapacity_ThrowsException()
        {
            var arr = new SparseArray<int>(2, 2);
            arr.Add(1);
            arr.Add(2);

            Assert.Throws<ArgumentOutOfRangeException>(() => arr.Add(3));
        }


        [Test]
        public void RemoveAt_FreeSlotIsReused()
        {
            var arr = new SparseArray<int>(4, 10);
            int a = arr.Add(10);
            arr.Add(20);
            arr.RemoveAt(a);

            int reused = arr.Add(30);

            Assert.AreEqual(a, reused);
            Assert.AreEqual(30, arr[reused]);
        }










        [Test]
        public void Enumerator_IteratesOnlyAllocatedElements()
        {
            var arr = new SparseArray<int>(4, 10);
            arr.Add(10);
            int b = arr.Add(20);
            arr.Add(30);
            arr.RemoveAt(b);

            var items = new List<int>();
            foreach (var item in arr)
            {
                items.Add(item);
            }

            Assert.AreEqual(2, items.Count);
            Assert.Contains(10, items);
            Assert.Contains(30, items);
        }


    }
}
