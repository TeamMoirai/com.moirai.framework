using System;
using System.Collections.Generic;

namespace Moirai.Atropos
{
    /// <summary>
    /// 版本化对象表：提供句柄安全、槽位复用的对象存储；配合 <see cref="VersionedRef{T}"/> 使用。
    /// </summary>
    /// <typeparam name="T">对象类型。</typeparam>
    public sealed class VersionedObjectTable<T> : IObjectVersionSource where T : class
    {
        private struct Slot
        {
            internal T Value;
            internal int Version;
            internal bool Alive;
        }

        private readonly List<Slot> _slots = new List<Slot>(16);
        private readonly List<int> _freeSlots = new List<int>(16);
        private int _nextVersion;

        /// <summary>当前存活对象数量。</summary>
        public int Count { get; private set; }

        /// <summary>添加对象并返回版本化引用。</summary>
        public VersionedRef<T> Add(T value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));

            int slotIndex;
            if (_freeSlots.Count > 0)
            {
                slotIndex = _freeSlots[_freeSlots.Count - 1];
                _freeSlots.RemoveAt(_freeSlots.Count - 1);
            }
            else
            {
                slotIndex = _slots.Count;
                _slots.Add(default);
            }

            int version = ++_nextVersion;
            _slots[slotIndex] = new Slot
            {
                Value = value,
                Version = version,
                Alive = true,
            };
            Count++;
            return new VersionedRef<T>(this, slotIndex, version, value);
        }

        /// <summary>按引用移除对象；陈旧或空引用安全返回 false。</summary>
        public bool Remove(in VersionedRef<T> reference)
        {
            if (!reference.TryGet(out _)) return false;
            return RemoveCore(reference.Id, reference.Version);
        }

        /// <summary>按实例标识与版本移除对象。</summary>
        public bool Remove(long id, int version) => RemoveCore(id, version);

        /// <summary>按引用取出对象；失效引用自动清空并返回 false。</summary>
        public bool TryGet(in VersionedRef<T> reference, out T value) => reference.TryGet(out value);

        /// <summary>查看指定标识/版本是否存活。</summary>
        public bool IsAlive(long id, int version)
        {
            if ((ulong)id >= (ulong)_slots.Count) return false;
            Slot slot = _slots[(int)id];
            return slot.Alive && slot.Version == version;
        }

        /// <summary>清空全部对象；所有旧引用随即失效。</summary>
        public void Clear()
        {
            _slots.Clear();
            _freeSlots.Clear();
            Count = 0;
        }

        private bool RemoveCore(long id, int version)
        {
            if ((ulong)id >= (ulong)_slots.Count) return false;

            int index = (int)id;
            Slot slot = _slots[index];
            if (!slot.Alive || slot.Version != version) return false;

            slot.Alive = false;
            slot.Value = null;
            _slots[index] = slot;
            _freeSlots.Add(index);
            Count--;
            return true;
        }
    }
}
