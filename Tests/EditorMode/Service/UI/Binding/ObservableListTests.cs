using System.Collections.Generic;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    public sealed class ObservableListTests
    {
        [Test]
        public void AddRange_一次通知包含全部新项()
        {
            var list = new ObservableList<int>();
            var changes = new List<CollectionChange<int>>();
            int changeCount = 0;
            int batchSize = 0;
            list.onCollectionChanged += c =>
            {
                changeCount++;
                batchSize = c.NewItems.Count;
            };

            list.AddRange(1, 2, 3);

            Assert.AreEqual(1, changeCount);
            Assert.AreEqual(3, batchSize);
            Assert.AreEqual(3, list.Count);
        }

        [Test]
        public void Add_通知单项与索引()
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

        [Test]
        public void Insert_通知插入索引()
        {
            var list = new ObservableList<int> { 1, 3 };
            var changes = new List<CollectionChange<int>>();
            int insertIndex = -1;
            int insertedValue = 0;
            list.onCollectionChanged += c =>
            {
                insertIndex = c.NewIndex;
                insertedValue = c.NewItems[0];
            };

            list.Insert(1, 2);

            Assert.AreEqual(1, insertIndex);
            Assert.AreEqual(2, insertedValue);
            Assert.AreEqual(new[] { 1, 2, 3 }, list.ToArray());
        }

        [Test]
        public void Remove_通知旧索引与旧项()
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

        [Test]
        public void RemoveAt_通知旧索引()
        {
            var list = new ObservableList<int> { 1, 2, 3 };
            var changes = new List<CollectionChange<int>>();
            list.onCollectionChanged += changes.Add;

            list.RemoveAt(0);

            Assert.AreEqual(1, changes.Count);
            Assert.AreEqual(0, changes[0].OldIndex);
        }

        [Test]
        public void Replace_索引器赋值_通知同索引()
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

        [Test]
        public void Move_通知新旧索引()
        {
            var list = new ObservableList<int> { 1, 2, 3, 4 };
            var changes = new List<CollectionChange<int>>();
            list.onCollectionChanged += changes.Add;

            list.Move(0, 3);

            Assert.AreEqual(1, changes.Count);
            Assert.AreEqual(ECollectionChangeType.Move, changes[0].Type);
            Assert.AreEqual(0, changes[0].OldIndex);
            Assert.AreEqual(3, changes[0].NewIndex);
            Assert.AreEqual(new[] { 2, 3, 4, 1 }, list.ToArray());
        }

        [Test]
        public void Clear_通知旧项快照且列表清空()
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

        [Test]
        public void 通知期间再入修改_各自成变更()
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

        [Test]
        public void IList契约_标准操作()
        {
            IList<int> list = new ObservableList<int>();
            list.Add(1);
            list.Add(2);

            Assert.IsFalse(list.IsReadOnly);
            Assert.AreEqual(2, list.Count);
            Assert.IsTrue(list.Contains(2));
            Assert.AreEqual(1, list.IndexOf(2));
            Assert.AreEqual(2, list[1]);

            var copied = new int[2];
            list.CopyTo(copied, 0);
            Assert.AreEqual(new[] { 1, 2 }, copied);
        }
    }
}
