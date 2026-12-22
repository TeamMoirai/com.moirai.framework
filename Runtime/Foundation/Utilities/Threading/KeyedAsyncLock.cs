using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Moirai.Atropos
{
    /// <summary>
    /// 按 key 异步串行锁租约；仅允许冷路径使用（存档槽位、重复加载去重、重连等）。
    /// </summary>
    public readonly struct KeyedLockLease : IDisposable
    {
        private readonly KeyedAsyncLock _owner;
        private readonly long _key;
        private readonly long _token;

        internal KeyedLockLease(KeyedAsyncLock owner, long key, long token)
        {
            _owner = owner;
            _key = key;
            _token = token;
        }

        /// <summary>释放锁；重复释放或陈旧租约安全无副作用。</summary>
        public void Dispose() => _owner?.Release(_key, _token);
    }

    /// <summary>
    /// Keyed 异步串行锁：同 key 的获取按 FIFO 串行，不同 key 并发；支持取消等待与无残留清理。
    /// </summary>
    /// <remarks>
    /// 使用 <see cref="TaskCompletionSource{TResult}"/> 完成等待，分配只发生在冷路径；
    /// 禁止在每帧热路径调用。等待取消不会影响当前持有者，也不会阻塞后续 waiter 获得锁。
    /// </remarks>
    public sealed class KeyedAsyncLock
    {
        private sealed class Waiter
        {
            internal readonly long Token;
            internal readonly TaskCompletionSource<bool> Completion;

            internal Waiter(long token)
            {
                Token = token;
                Completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        private sealed class Entry
        {
            internal bool Locked;
            internal long HolderToken;
            internal readonly Queue<Waiter> Waiters = new Queue<Waiter>();
        }

        private readonly object _gate = new object();
        private readonly Dictionary<long, Entry> _entries = new Dictionary<long, Entry>();
        private long _nextToken;

        /// <summary>当前被持有的 key 数量。</summary>
        public int ActiveKeyCount
        {
            get
            {
                lock (_gate)
                {
                    int count = 0;
                    foreach (KeyValuePair<long, Entry> pair in _entries)
                    {
                        if (pair.Value.Locked) count++;
                    }
                    return count;
                }
            }
        }

        /// <summary>当前等待中的请求总数。</summary>
        public int WaitingCount
        {
            get
            {
                lock (_gate)
                {
                    int count = 0;
                    foreach (KeyValuePair<long, Entry> pair in _entries)
                    {
                        count += pair.Value.Waiters.Count;
                    }
                    return count;
                }
            }
        }

        /// <summary>获取指定 key 的锁；同一 key 上的并发调用按 FIFO 串行。</summary>
        public async ValueTask<KeyedLockLease> AcquireAsync(long key, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Waiter waiter = null;
            long token;
            lock (_gate)
            {
                if (!_entries.TryGetValue(key, out Entry entry))
                {
                    entry = new Entry();
                    _entries.Add(key, entry);
                }

                token = ++_nextToken;
                if (!entry.Locked)
                {
                    entry.Locked = true;
                    entry.HolderToken = token;
                    return new KeyedLockLease(this, key, token);
                }

                waiter = new Waiter(token);
                entry.Waiters.Enqueue(waiter);
            }

            using (cancellationToken.Register(static state =>
            {
                var pending = (Waiter)state;
                pending.Completion.TrySetCanceled();
            }, waiter))
            {
                await waiter.Completion.Task.ConfigureAwait(false);
            }

            return new KeyedLockLease(this, key, token);
        }

        internal void Release(long key, long token)
        {
            lock (_gate)
            {
                if (!_entries.TryGetValue(key, out Entry entry)) return;
                if (!entry.Locked || entry.HolderToken != token) return;

                while (entry.Waiters.Count > 0)
                {
                    Waiter next = entry.Waiters.Dequeue();
                    if (next.Completion.Task.IsCompleted) continue;

                    if (next.Completion.TrySetResult(true))
                    {
                        entry.HolderToken = next.Token;
                        return;
                    }
                }

                entry.Locked = false;
                entry.HolderToken = 0;
                if (entry.Waiters.Count == 0)
                {
                    _entries.Remove(key);
                }
            }
        }
    }
}
