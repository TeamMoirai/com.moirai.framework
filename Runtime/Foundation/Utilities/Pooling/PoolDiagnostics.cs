using System;
using System.Collections.Generic;

namespace Moirai.Atropos.Pooling
{
    /// <summary>单个池的只读统计快照。</summary>
    public readonly struct PoolSnapshot
    {
        /// <summary>池类型标识（类型全名）。</summary>
        public readonly string PoolType;

        /// <summary>当前借出数量。</summary>
        public readonly int ActiveCount;

        /// <summary>当前空闲缓存数量。</summary>
        public readonly int FreeCount;

        /// <summary>历史峰值借出数量。</summary>
        public readonly int PeakActiveCount;

        /// <summary>累计创建对象数量。</summary>
        public readonly int CreatedCount;

        /// <summary>累计借出次数。</summary>
        public readonly long AcquireCount;

        /// <summary>累计归还次数。</summary>
        public readonly long ReleaseCount;

        /// <summary>创建池统计快照。</summary>
        public PoolSnapshot(
            string poolType,
            int activeCount,
            int freeCount,
            int peakActiveCount,
            int createdCount,
            long acquireCount,
            long releaseCount)
        {
            PoolType = poolType ?? string.Empty;
            ActiveCount = activeCount;
            FreeCount = freeCount;
            PeakActiveCount = peakActiveCount;
            CreatedCount = createdCount;
            AcquireCount = acquireCount;
            ReleaseCount = releaseCount;
        }

        /// <inheritdoc />
        public override string ToString()
            => $"{PoolType}: active={ActiveCount}, free={FreeCount}, peak={PeakActiveCount}";
    }

    /// <summary>池统计探针：由对象池与数组池实现，供诊断聚合只读快照。</summary>
    public interface IPoolDiagnostics
    {
        /// <summary>获取池类型标识。</summary>
        string PoolType { get; }

        /// <summary>尝试获取当前池统计快照；池已释放时返回 <c>false</c>。</summary>
        bool TryGetSnapshot(out PoolSnapshot snapshot);
    }

    /// <summary>池诊断登记表：按弱引用聚合已创建池的只读快照，不持有池生命周期。</summary>
    public static class PoolDiagnostics
    {
        private static readonly object s_Gate = new object();
        private static readonly List<WeakReference<IPoolDiagnostics>> s_Pools = new List<WeakReference<IPoolDiagnostics>>(8);

        /// <summary>登记一个池诊断探针。</summary>
        public static void Register(IPoolDiagnostics pool)
        {
            if (pool == null) return;
            lock (s_Gate)
            {
                s_Pools.Add(new WeakReference<IPoolDiagnostics>(pool));
            }
        }

        /// <summary>获取全部存活池的只读统计快照（无副作用，不创建池）。</summary>
        public static PoolSnapshot[] GetSnapshot()
        {
            lock (s_Gate)
            {
                if (s_Pools.Count == 0) return Array.Empty<PoolSnapshot>();

                var result = new List<PoolSnapshot>(s_Pools.Count);
                for (int i = s_Pools.Count - 1; i >= 0; i--)
                {
                    if (!s_Pools[i].TryGetTarget(out IPoolDiagnostics pool))
                    {
                        s_Pools.RemoveAt(i);
                        continue;
                    }

                    if (pool.TryGetSnapshot(out PoolSnapshot snapshot))
                    {
                        result.Add(snapshot);
                    }
                    else
                    {
                        s_Pools.RemoveAt(i);
                    }
                }
                return result.ToArray();
            }
        }

        /// <summary>清空登记表（测试/会话重置用）。</summary>
        public static void Clear()
        {
            lock (s_Gate)
            {
                s_Pools.Clear();
            }
        }
    }
}
