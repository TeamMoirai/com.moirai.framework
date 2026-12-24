using System.Collections.Generic;

namespace Moirai.Atropos
{
    /// <summary>
    /// PlayerLoop 订户/回调连续失败计数跟踪器。
    /// </summary>
    /// <remarks>
    /// 活跃失败集合以字典实际条目为准：任一条目成功一次即移出跟踪，最后一个失败项恢复后 <see cref="HasFailures"/> <br />
    /// 自动回到 false，健康轮询不再触发字典查询；字典本身保留容量供后续异常复用且仅在首次失败时分配。
    /// </remarks>
    internal sealed class PlayerLoopFailureTracker<T> where T : class
    {
        private readonly int _initialCapacity;
        private Dictionary<T, int> _failures;

        /// <summary>
        /// 创建指定初始容量的失败跟踪器（字典按需懒分配）。
        /// </summary>
        /// <param name="initialCapacity">失败字典初始容量。</param>
        public PlayerLoopFailureTracker(int initialCapacity)
        {
            _initialCapacity = initialCapacity;
        }

        /// <summary>当前是否仍有处于连续失败状态的跟踪项。</summary>
        internal bool HasFailures => _failures != null && _failures.Count > 0;

        /// <summary>
        /// 记录一次成功执行：若该项此前失败过则移出失败集合并清零连续计数。
        /// </summary>
        /// <param name="key">执行成功的订户或回调。</param>
        internal void RecordSuccess(T key)
        {
            if (_failures == null || _failures.Count == 0) return;
            _failures.Remove(key);
        }

        /// <summary>
        /// 记录一次连续失败并返回当前连续失败次数。
        /// </summary>
        /// <param name="key">执行失败的订户或回调。</param>
        /// <returns>递增后的连续失败次数。</returns>
        internal int RecordFailure(T key)
        {
            _failures ??= new Dictionary<T, int>(_initialCapacity);
            int failures = _failures.TryGetValue(key, out int previous) ? previous + 1 : 1;
            _failures[key] = failures;
            return failures;
        }

        /// <summary>
        /// 从失败跟踪中移除指定项（重新注册或熔断摘除时清零其计数）。
        /// </summary>
        /// <param name="key">要移除的订户或回调。</param>
        internal void Remove(T key)
        {
            if (_failures != null && _failures.Count != 0) _failures.Remove(key);
        }

        /// <summary>
        /// 清空全部失败跟踪计数。
        /// </summary>
        internal void Clear()
        {
            _failures?.Clear();
        }
    }
}
