using System;
using System.Collections.Generic;

namespace Moirai.Atropos.Pooling
{
    /// <summary>
    /// 对象租约句柄：绑定池代次、槽位与版本；可复制，重复释放幂等，槽位复用后旧租约自动失效。
    /// </summary>
    /// <typeparam name="T">池化对象类型。</typeparam>
    public readonly struct PoolLease<T> : IDisposable where T : class
    {
        private readonly ObjectPool<T> _owner;
        private readonly int _generation;
        private readonly int _slot;
        private readonly int _version;

        internal PoolLease(ObjectPool<T> owner, int generation, int slot, int version)
        {
            _owner = owner;
            _generation = generation;
            _slot = slot;
            _version = version;
        }

        /// <summary>租约当前是否有效。</summary>
        public bool IsValid
            => _owner != null && _owner.IsLeased(_generation, _slot, _version);

        /// <summary>租借对象；租约失效或对象已归还时返回 null。</summary>
        public T Value
            => _owner != null && _owner.TryGetLeased(_generation, _slot, _version, out T item) ? item : null;

        /// <summary>归还对象；重复释放或陈旧租约返回 false。</summary>
        public bool Release()
            => _owner != null && _owner.Release(_generation, _slot, _version);

        /// <inheritdoc />
        public void Dispose() => _ = Release();
    }

    /// <summary>
    /// 泛型对象池：租约句柄、主动 Trim、诊断计数与稳态零分配 Acquire/Release。
    /// </summary>
    /// <typeparam name="T">池化对象类型。</typeparam>
    public sealed class ObjectPool<T> : IDisposable, IPoolDiagnostics where T : class
    {
        private struct Slot
        {
            internal T Item;
            internal int Version;
            internal bool Leased;
        }

        private readonly Func<T> _factory;
        private readonly Action<T> _onGet;
        private readonly Action<T> _onRelease;
        private readonly Action<T> _onDestroy;
        private readonly int _maxFree;
        private readonly List<Slot> _slots = new List<Slot>(16);
        private readonly List<int> _freeCached = new List<int>(16);
        private readonly List<int> _emptySlots = new List<int>(16);

        private int _generation = 1;
        private int _nextVersion;
        private int _activeCount;
        private int _peakActiveCount;
        private int _createdCount;
        private int _acquireCount;
        private int _releaseCount;
        private bool _disposed;

        /// <summary>
        /// 创建对象池。
        /// </summary>
        /// <param name="factory">对象工厂，必须非空。</param>
        /// <param name="maxFree">空闲缓存上限；&lt;=0 表示不限制。</param>
        /// <param name="onGet">借出时回调。</param>
        /// <param name="onRelease">归还时回调（对象销毁前）。</param>
        /// <param name="onDestroy">淘汰/清空时回调。</param>
        /// <param name="capacity">预热容量。</param>
        public ObjectPool(
            Func<T> factory,
            int maxFree = 64,
            Action<T> onGet = null,
            Action<T> onRelease = null,
            Action<T> onDestroy = null,
            int capacity = 0)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
            _maxFree = maxFree;
            _onGet = onGet;
            _onRelease = onRelease;
            _onDestroy = onDestroy;
            PoolDiagnostics.Register(this);
            if (capacity > 0) Prewarm(capacity);
        }

        /// <inheritdoc />
        public string PoolType => typeof(ObjectPool<T>).FullName;

        /// <inheritdoc />
        public bool TryGetSnapshot(out PoolSnapshot snapshot)
        {
            if (_disposed)
            {
                snapshot = default;
                return false;
            }

            snapshot = new PoolSnapshot(
                PoolType,
                _activeCount,
                _freeCached.Count,
                _peakActiveCount,
                _createdCount,
                _acquireCount,
                _releaseCount);
            return true;
        }

        /// <summary>当前借出对象数量。</summary>
        public int ActiveCount => _activeCount;

        /// <summary>当前空闲缓存对象数量。</summary>
        public int FreeCount => _freeCached.Count;

        /// <summary>历史峰值借出数量。</summary>
        public int PeakActiveCount => _peakActiveCount;

        /// <summary>累计创建对象数量。</summary>
        public int CreatedCount => _createdCount;

        /// <summary>累计借出次数。</summary>
        public int AcquireCount => _acquireCount;

        /// <summary>累计归还次数。</summary>
        public int ReleaseCount => _releaseCount;

        /// <summary>预热指定数量的空闲对象。</summary>
        public void Prewarm(int count)
        {
            ThrowIfDisposed();
            if (count <= 0) return;

            int target = _freeCached.Count + count;
            while (_freeCached.Count < target)
            {
                int slotIndex = AcquireSlot();
                T item = CreateItem();
                Slot slot = _slots[slotIndex];
                slot.Item = item;
                _slots[slotIndex] = slot;
                _freeCached.Add(slotIndex);
            }
        }

        /// <summary>借出对象。</summary>
        public PoolLease<T> Acquire()
        {
            ThrowIfDisposed();
            int slotIndex;
            T item;

            if (_freeCached.Count > 0)
            {
                slotIndex = _freeCached[_freeCached.Count - 1];
                _freeCached.RemoveAt(_freeCached.Count - 1);
                item = _slots[slotIndex].Item;
                if (item == null)
                {
                    item = CreateItem();
                }
            }
            else
            {
                slotIndex = AcquireSlot();
                item = CreateItem();
            }

            int version = ++_nextVersion;
            _slots[slotIndex] = new Slot
            {
                Item = item,
                Version = version,
                Leased = true,
            };

            _activeCount++;
            _acquireCount++;
            if (_activeCount > _peakActiveCount) _peakActiveCount = _activeCount;

            if (_onGet != null)
            {
                try
                {
                    _onGet(item);
                }
                catch
                {
                    ReturnSlot(slotIndex, version, item, false);
                    throw;
                }
            }

            return new PoolLease<T>(this, _generation, slotIndex, version);
        }

        internal bool IsLeased(int generation, int slot, int version)
        {
            return !_disposed
                && generation == _generation
                && (uint)slot < (uint)_slots.Count
                && _slots[slot].Leased
                && _slots[slot].Version == version;
        }

        internal bool TryGetLeased(int generation, int slot, int version, out T item)
        {
            if (IsLeased(generation, slot, version))
            {
                item = _slots[slot].Item;
                return true;
            }
            item = null;
            return false;
        }

        internal bool Release(int generation, int slot, int version)
        {
            if (!IsLeased(generation, slot, version)) return false;

            T item = _slots[slot].Item;
            ReturnSlot(slot, version, item, true);
            return true;
        }

        /// <summary>淘汰空闲缓存，保留最多 <paramref name="targetFree"/> 个对象。</summary>
        public void Trim(int targetFree)
        {
            ThrowIfDisposed();
            if (targetFree < 0) targetFree = 0;

            while (_freeCached.Count > targetFree)
            {
                int index = _freeCached.Count - 1;
                int slotIndex = _freeCached[index];
                _freeCached.RemoveAt(index);
                T item = _slots[slotIndex].Item;
                _slots[slotIndex] = new Slot
                {
                    Item = null,
                    Version = _slots[slotIndex].Version,
                    Leased = false,
                };
                _emptySlots.Add(slotIndex);
                DestroyItem(item);
            }
        }

        /// <summary>清空全部租出与空闲对象并递增代次；所有旧租约立即失效。</summary>
        public void Clear()
        {
            if (_disposed) return;

            for (int i = 0; i < _slots.Count; i++)
            {
                T item = _slots[i].Item;
                if (item != null) DestroyItem(item);
            }

            _slots.Clear();
            _freeCached.Clear();
            _emptySlots.Clear();
            _activeCount = 0;
            _generation++;
            if (_generation == 0) _generation = 1;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed) return;
            Clear();
            _disposed = true;
        }

        private void ReturnSlot(int slotIndex, int version, T item, bool incrementReleaseCount)
        {
            if (incrementReleaseCount)
            {
                _activeCount--;
                _releaseCount++;
            }

            if (_onRelease != null && item != null)
            {
                try
                {
                    _onRelease(item);
                }
                finally
                {
                    CompleteReturn(slotIndex, version, item);
                }
            }
            else
            {
                CompleteReturn(slotIndex, version, item);
            }
        }

        private void CompleteReturn(int slotIndex, int version, T item)
        {
            Slot slot = _slots[slotIndex];
            if (slot.Version != version) return;

            if (item != null && (_maxFree <= 0 || _freeCached.Count < _maxFree))
            {
                slot.Item = item;
                slot.Leased = false;
                _slots[slotIndex] = slot;
                _freeCached.Add(slotIndex);
                return;
            }

            slot.Item = null;
            slot.Leased = false;
            _slots[slotIndex] = slot;
            _emptySlots.Add(slotIndex);
            DestroyItem(item);
        }

        private int AcquireSlot()
        {
            if (_emptySlots.Count > 0)
            {
                int index = _emptySlots[_emptySlots.Count - 1];
                _emptySlots.RemoveAt(_emptySlots.Count - 1);
                return index;
            }

            int slotIndex = _slots.Count;
            _slots.Add(default);
            return slotIndex;
        }

        private T CreateItem()
        {
            T item = _factory();
            if (item == null)
            {
                throw new InvalidOperationException("ObjectPool factory returned null.");
            }
            _createdCount++;
            return item;
        }

        private void DestroyItem(T item)
        {
            if (item == null) return;
            _onDestroy?.Invoke(item);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ObjectPool<T>));
        }
    }

    /// <summary>池创建入口，供业务/测试按统一命名空间访问。</summary>
    public static class Pools
    {
        /// <summary>创建对象池。</summary>
        public static ObjectPool<T> CreateObjectPool<T>(
            Func<T> factory,
            int maxFree = 64,
            Action<T> onGet = null,
            Action<T> onRelease = null,
            Action<T> onDestroy = null,
            int capacity = 0) where T : class
            => new ObjectPool<T>(factory, maxFree, onGet, onRelease, onDestroy, capacity);

        /// <summary>创建数组缓冲池。</summary>
        public static ArrayPool<T> CreateArrayPool<T>(
            int maxArrayLength = 1024 * 1024,
            int maxPerBucket = 32,
            bool clearOnReturn = false)
            => new ArrayPool<T>(maxArrayLength, maxPerBucket, clearOnReturn);
    }
}
