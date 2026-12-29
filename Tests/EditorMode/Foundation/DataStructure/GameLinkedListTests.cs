using System.Collections.Generic;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.DataStructure
{
    /// <summary>
    /// 验证 <see cref="GameLinkedList{T}"/> 的头尾插入、节点前后插入、按值/按节点移除、查找、节点缓存复用与枚举遍历等行为。
    /// </summary>
    public class GameLinkedListTests
    {


        [Test]
        public void AddLast_AppendsToEnd()
        {
            var list = new GameLinkedList<int>();
            list.AddLast(1);
            list.AddLast(2);
            list.AddLast(3);

            Assert.AreEqual(1, list.First.Value);
            Assert.AreEqual(3, list.Last.Value);
            Assert.AreEqual(3, list.Count);
        }














        [Test]
        public void ClearCachedNodes_ResetsCachedCount()
        {
            var list = new GameLinkedList<int>();
            list.AddLast(1);
            list.Remove(1);

            Assert.AreEqual(1, list.CachedNodeCount);

            list.ClearCachedNodes();

            Assert.AreEqual(0, list.CachedNodeCount);
        }


        [Test]
        public void CopyTo_CopiesAllElements()
        {
            var list = new GameLinkedList<int>();
            list.AddLast(10);
            list.AddLast(20);
            list.AddLast(30);

            var arr = new int[3];
            list.CopyTo(arr, 0);

            Assert.AreEqual(10, arr[0]);
            Assert.AreEqual(20, arr[1]);
            Assert.AreEqual(30, arr[2]);
        }

        [Test]
        public void Enumerator_IteratesInOrder()
        {
            var list = new GameLinkedList<int>();
            list.AddLast(1);
            list.AddLast(2);
            list.AddLast(3);

            var values = new List<int>();
            foreach (var v in list)
            {
                values.Add(v);
            }

            Assert.AreEqual(3, values.Count);
            Assert.AreEqual(1, values[0]);
            Assert.AreEqual(2, values[1]);
            Assert.AreEqual(3, values[2]);
        }

    }
}
