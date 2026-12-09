using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 可观察列表：IList 标准操作 + 批量追加 + 移动，全部经结构化变更事件增量通知。
    /// </summary>
    /// <typeparam name="T">项类型。</typeparam>
    /// <remarks>
    /// 通知复用池化快照（通知完成后归还）；枚举建议经索引遍历（<c>IEnumerable</c> 通道有装箱）。
    /// </remarks>
    public sealed class ObservableList<T> : IList<T>, IReadOnlyList<T>
    {
        /// <summary> backing 列表。</summary>
        private readonly List<T> _items = new List<T>(16);

        /// <summary>集合结构化变更事件。</summary>
        public event Action<CollectionChange<T>> onCollectionChanged;

        /// <summary>获取当前项数量。</summary>
        public int Count => _items.Count;

        /// <summary>获取集合是否只读；恒为假。</summary>
        public bool IsReadOnly => false;

        /// <summary>
        /// 获取或设置指定索引项；赋值产生 <see cref="ECollectionChangeType.Replace"/> 变更。
        /// </summary>
        /// <param name="index">项索引。</param>
        public T this[int index]
        {
            get => _items[index];
            set
            {
                var old = _items[index];
                _items[index] = value;
                NotifyReplace(index, value, old);
            }
        }

        /// <summary>
        /// 追加一项。
        /// </summary>
        /// <param name="item">项。</param>
        public void Add(T item)
        {
            _items.Add(item);
            NotifyAddSingle(_items.Count - 1, item);
        }

        /// <summary>
        /// 批量追加：整批合并为一次 <see cref="ECollectionChangeType.Add"/> 变更。
        /// </summary>
        /// <param name="items">待追加项。</param>
        public void AddRange(params T[] items)
        {
            if (items == null)
            {
                throw new ArgumentNullException(nameof(items));
            }

            if (items.Length == 0)
            {
                return;
            }

            _items.AddRange(items);
            NotifyAddBatch(_items.Count - items.Length, items);
        }

        /// <summary>
        /// 插入一项。
        /// </summary>
        /// <param name="index">插入索引。</param>
        /// <param name="item">项。</param>
        public void Insert(int index, T item)
        {
            _items.Insert(index, item);
            NotifyAddSingle(index, item);
        }

        /// <summary>
        /// 移除首个匹配项。
        /// </summary>
        /// <param name="item">项。</param>
        /// <returns>移除成功时为真。</returns>
        public bool Remove(T item)
        {
            var index = _items.IndexOf(item);
            if (index < 0)
            {
                return false;
            }

            RemoveAt(index);
            return true;
        }

        /// <summary>
        /// 移除指定索引项。
        /// </summary>
        /// <param name="index">项索引。</param>
        public void RemoveAt(int index)
        {
            var old = _items[index];
            _items.RemoveAt(index);
            NotifyRemove(index, old);
        }

        /// <summary>
        /// 把指定索引项移动到目标索引。
        /// </summary>
        /// <param name="oldIndex">旧索引。</param>
        /// <param name="newIndex">新索引。</param>
        public void Move(int oldIndex, int newIndex)
        {
            var item = _items[oldIndex];
            _items.RemoveAt(oldIndex);
            _items.Insert(newIndex, item);
            NotifyMove(oldIndex, newIndex, item);
        }

        /// <summary>
        /// 清空列表。
        /// </summary>
        public void Clear()
        {
            var snapshot = CollectionChangePool<T>.Rent();
            snapshot.AddRange(_items);
            _items.Clear();
            Notify(new CollectionChange<T>(ECollectionChangeType.Clear, -1, -1, null, snapshot));
            CollectionChangePool<T>.Return(snapshot);
        }

        /// <summary>
        /// 复制当前项到新数组。
        /// </summary>
        /// <returns>项数组。</returns>
        public T[] ToArray()
        {
            return _items.ToArray();
        }

        /// <summary>
        /// 查询是否包含指定项。
        /// </summary>
        /// <param name="item">项。</param>
        /// <returns>包含为真。</returns>
        public bool Contains(T item)
        {
            return _items.Contains(item);
        }

        /// <summary>
        /// 取指定项首个索引。
        /// </summary>
        /// <param name="item">项。</param>
        /// <returns>索引；未命中为 -1。</returns>
        public int IndexOf(T item)
        {
            return _items.IndexOf(item);
        }

        /// <summary>
        /// 复制到目标数组。
        /// </summary>
        /// <param name="array">目标数组。</param>
        /// <param name="arrayIndex">起始索引。</param>
        public void CopyTo(T[] array, int arrayIndex)
        {
            _items.CopyTo(array, arrayIndex);
        }

        /// <summary>
        /// 取泛型枚举器。
        /// </summary>
        /// <returns>枚举器。</returns>
        public IEnumerator<T> GetEnumerator()
        {
            return _items.GetEnumerator();
        }

        /// <summary>
        /// 取非泛型枚举器。
        /// </summary>
        /// <returns>枚举器。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [SuppressMessage("Performance", "MA6000", Justification = "非泛型 IEnumerable/IEnumerator 接口契约，枚举器装箱为契约固有开销")]
        IEnumerator IEnumerable.GetEnumerator()
        {
            return _items.GetEnumerator();
        }

        /// <summary>
        /// 发出单项 Add 变更并归还快照。
        /// </summary>
        private void NotifyAddSingle(int index, T item)
        {
            var rented = CollectionChangePool<T>.Rent();
            rented.Add(item);
            Notify(new CollectionChange<T>(ECollectionChangeType.Add, index, -1, rented, null));
            CollectionChangePool<T>.Return(rented);
        }

        /// <summary>
        /// 发出批量 Add 变更并归还快照。
        /// </summary>
        private void NotifyAddBatch(int index, T[] batch)
        {
            var rented = CollectionChangePool<T>.Rent();
            rented.AddRange(batch);
            Notify(new CollectionChange<T>(ECollectionChangeType.Add, index, -1, rented, null));
            CollectionChangePool<T>.Return(rented);
        }

        /// <summary>
        /// 发出 Remove 变更并归还快照。
        /// </summary>
        private void NotifyRemove(int index, T old)
        {
            var rented = CollectionChangePool<T>.Rent();
            rented.Add(old);
            Notify(new CollectionChange<T>(ECollectionChangeType.Remove, -1, index, null, rented));
            CollectionChangePool<T>.Return(rented);
        }

        /// <summary>
        /// 发出 Replace 变更并归还快照。
        /// </summary>
        private void NotifyReplace(int index, T newitem, T old)
        {
            var newSnapshot = CollectionChangePool<T>.Rent();
            newSnapshot.Add(newitem);
            var oldSnapshot = CollectionChangePool<T>.Rent();
            oldSnapshot.Add(old);
            Notify(new CollectionChange<T>(ECollectionChangeType.Replace, index, index, newSnapshot, oldSnapshot));
            CollectionChangePool<T>.Return(newSnapshot);
            CollectionChangePool<T>.Return(oldSnapshot);
        }

        /// <summary>
        /// 发出 Move 变更并归还快照。
        /// </summary>
        private void NotifyMove(int oldIndex, int newIndex, T item)
        {
            var rented = CollectionChangePool<T>.Rent();
            rented.Add(item);
            Notify(new CollectionChange<T>(ECollectionChangeType.Move, newIndex, oldIndex, rented, rented));
            CollectionChangePool<T>.Return(rented);
        }

        /// <summary>
        /// 发出变更事件。
        /// </summary>
        /// <param name="change">变更载荷。</param>
        private void Notify(CollectionChange<T> change)
        {
            onCollectionChanged?.Invoke(change);
        }
    }
}
