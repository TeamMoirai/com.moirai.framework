using System;
using System.Collections.Generic;

namespace Moirai.Atropos.Pooling
{
    /// <summary>
    /// 泛型数组缓冲池：按容量分桶复用数组，Rent/Return 稳态零托管分配。
    /// </summary>
    /// <typeparam name="T">数组元素类型。</typeparam>
    public sealed class ArrayPool<T> : IDisposable, IPoolDiagnostics
    {
        private const int MIN_BUCKET = 4;
        private const int MIN_BUCKET_SHIFT = 2;
        private const int MAX_BUCKET_SHIFT = 30;

        private readonly List<T[]>[] _buckets;
        private readonly int _maxArrayLength;
        private readonly int _maxPerBucket;
        private readonly bool _clearOnReturn;

        /// <summary>创建数组池。</summary>
        /// <param name="maxArrayLength">允许缓存的最大数组长度；更大的数组归还时直接丢弃。</param>
        /// <param name="maxPerBucket">每个容量桶最多缓存数组数量。</param>
        /// <param name="clearOnReturn">归还时是否清空数组内容（引用类型建议按需开启）。</param>
        public ArrayPool(int maxArrayLength = 1024 * 1024, int maxPerBucket = 32, bool clearOnReturn = false)
        {
            if (maxArrayLength < MIN_BUCKET) maxArrayLength = MIN_BUCKET;
            if (maxPerBucket < 0) maxPerBucket = 0;

            _maxArrayLength = maxArrayLength;
            _maxPerBucket = maxPerBucket;
            _clearOnReturn = clearOnReturn;
            _buckets = new List<T[]>[MAX_BUCKET_SHIFT + 1];
            PoolDiagnostics.Register(this);
        }

        /// <inheritdoc />
        public string PoolType => typeof(ArrayPool<T>).FullName;

        /// <inheritdoc />
        public bool TryGetSnapshot(out PoolSnapshot snapshot)
        {
            int cached = 0;
            for (int i = 0; i < _buckets.Length; i++)
            {
                if (_buckets[i] != null) cached += _buckets[i].Count;
            }

            snapshot = new PoolSnapshot(PoolType, 0, cached, 0, 0, 0, 0);
            return true;
        }

        /// <summary>租用长度不小于 <paramref name="minimumLength"/> 的数组。</summary>
        public T[] Rent(int minimumLength)
        {
            if (minimumLength < 0) throw new ArgumentOutOfRangeException(nameof(minimumLength));
            if (minimumLength == 0) minimumLength = 1;

            if (minimumLength > _maxArrayLength)
            {
                return new T[minimumLength];
            }

            int bucket = BucketIndex(minimumLength);
            List<T[]> list = _buckets[bucket];
            if (list != null && list.Count > 0)
            {
                int last = list.Count - 1;
                T[] array = list[last];
                list.RemoveAt(last);
                return array;
            }

            return new T[1 << bucket];
        }

        /// <summary>归还数组；超限或非 2 的幂长度数组直接丢弃。</summary>
        public void Return(T[] array)
        {
            if (array == null) return;

            if (_clearOnReturn && array.Length > 0)
            {
                Array.Clear(array, 0, array.Length);
            }

            int length = array.Length;
            if (length < MIN_BUCKET || length > _maxArrayLength) return;

            int bucket = BucketIndex(length);
            if ((1 << bucket) != length) return;
            if (_maxPerBucket == 0) return;

            List<T[]> list = _buckets[bucket];
            if (list == null)
            {
                list = new List<T[]>(4);
                _buckets[bucket] = list;
            }

            if (list.Count >= _maxPerBucket) return;
            list.Add(array);
        }

        /// <summary>清空全部缓存数组（仅释放池对其引用，不强制压缩 GC）。</summary>
        public void Clear()
        {
            for (int i = 0; i < _buckets.Length; i++)
            {
                _buckets[i]?.Clear();
            }
        }

        /// <summary>当前缓存数组总数（诊断用）。</summary>
        public int CachedCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < _buckets.Length; i++)
                {
                    if (_buckets[i] != null) total += _buckets[i].Count;
                }
                return total;
            }
        }

        /// <inheritdoc />
        public void Dispose() => Clear();

        private static int BucketIndex(int length)
        {
            int bucket = MIN_BUCKET_SHIFT;
            int size = MIN_BUCKET;
            while (size < length && bucket < MAX_BUCKET_SHIFT)
            {
                size <<= 1;
                bucket++;
            }
            return bucket;
        }
    }
}
