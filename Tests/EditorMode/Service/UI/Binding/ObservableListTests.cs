using System.Collections.Generic;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    public sealed class ObservableListTests
    {
        /// <summary>
        /// 原名：Add_通知单项与索引
        /// </summary>
        [Test]
        public void Add_RaisesSingleItemAndIndex()
        {
            var list = new ObservableList<int>();
            var indices = new List<int>();
            var items = new List<int>();
            list.onCollectionChanged += c =>
            {
                indices.Add(c.NewIndex);
                items.Add(c.NewItems[0]);
            };

            list.Add(7);
            list.Add(9);

            Assert.AreEqual(new[] { 0, 1 }, indices);
            Assert.AreEqual(new[] { 7, 9 }, items);
        }

        /// <summary>
        /// 原名：Remove_通知旧索引与旧项
        /// </summary>
        [Test]
        public void Remove_RaisesOldIndexAndItem()
        {
            var list = new ObservableList<int> { 1, 2, 3 };
            var changes = new List<CollectionChange<int>>();
            int type = -1;
            int oldIndex = -1;
            int oldValue = 0;
            list.onCollectionChanged += c =>
            {
                type = (int)c.Type;
                oldIndex = c.OldIndex;
                oldValue = c.OldItems[0];
            };

            Assert.IsTrue(list.Remove(2));

            Assert.AreEqual((int)ECollectionChangeType.Remove, type);
            Assert.AreEqual(1, oldIndex);
            Assert.AreEqual(2, oldValue);
        }

        /// <summary>
        /// 原名：Replace_索引器赋值_通知同索引
        /// </summary>
        [Test]
        public void Replace_IndexerAssignment_RaisesSameIndex()
        {
            var list = new ObservableList<int> { 1, 2, 3 };
            var changes = new List<CollectionChange<int>>();
            int type = -1;
            int newIndex = -1;
            int newValue = 0;
            int oldValue = 0;
            list.onCollectionChanged += c =>
            {
                type = (int)c.Type;
                newIndex = c.NewIndex;
                newValue = c.NewItems[0];
                oldValue = c.OldItems[0];
            };

            list[1] = 9;

            Assert.AreEqual((int)ECollectionChangeType.Replace, type);
            Assert.AreEqual(1, newIndex);
            Assert.AreEqual(9, newValue);
            Assert.AreEqual(2, oldValue);
        }

        /// <summary>
        /// 原名：Clear_通知旧项快照且列表清空
        /// </summary>
        [Test]
        public void Clear_NotifiesOldItemsSnapshot_AndEmptiesList()
        {
            var list = new ObservableList<int> { 1, 2, 3 };
            var changes = new List<CollectionChange<int>>();
            int type = -1;
            int oldCount = 0;
            list.onCollectionChanged += c =>
            {
                type = (int)c.Type;
                oldCount = c.OldItems.Count;
            };

            list.Clear();

            Assert.AreEqual((int)ECollectionChangeType.Clear, type);
            Assert.AreEqual(3, oldCount);
            Assert.AreEqual(0, list.Count);
        }

        /// <summary>
        /// 原名：通知期间再入修改_各自成变更
        /// </summary>
        [Test]
        public void ReentrantChangeDuringNotification_ProducesSeparateChanges()
        {
            var list = new ObservableList<int>();
            var changes = new List<CollectionChange<int>>();
            list.onCollectionChanged += c =>
            {
                changes.Add(c);
                if (changes.Count == 1 && c.NewItems[0] == 1)
                {
                    list.Add(2); // 通知期间再入修改
                }
            };

            list.Add(1);

            Assert.AreEqual(2, changes.Count, "再入修改应产生独立变更。");
            Assert.AreEqual(2, list.Count);
        }

    }
}
