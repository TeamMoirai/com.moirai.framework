using UnityEngine.Scripting.APIUpdating;
using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos
{
    /// <summary>
    /// 默认字符串构建器工具实现。
    /// </summary>
    /// <remarks>
    /// 取用优先级 <c>StringBuilderCache</c>（ThreadStatic 单槽缓存，单线程零分配）&gt; <c>StringBuilderPool</c>（栈式多槽池，多线程/高频下减少分配）&gt; <br />
    /// <c>new StringBuilder</c>；
    /// 适配器实例由 <c>AdapterPool</c> 池化，避免堆分配。
    /// </remarks>
    [ProviderDisplay(title: "默认构建器", description: "StringBuilderCache/池化适配器近零分配，无第三方依赖")]
    [Serializable]
    [MovedFrom(true, "Moirai.Atropos", "Moirai.Atropos", "DefaultStringHandler")]
    internal sealed class DefaultStringPolicy : StringPolicy
    {
        // StringBuilderCache: ThreadStatic 单槽缓存（优先）
        [ThreadStatic] // 每线程独立副本
        private static StringBuilder s_CacheStringBuilder;
        private const int MAX_CACHE_SIZE = 512;

        // StringBuilderPool: Stack-based 多槽池（回退）
        private static readonly Stack<StringBuilder> s_Pool = new Stack<StringBuilder>();
        private const int MAX_POOL_SIZE = 32;
        private const int MAX_POOL_CAPACITY = 1024;

        // AdapterPool: 池化适配器实例（0GC 关键）
        private static readonly Stack<DefaultStringBuilder> s_AdapterPool = new Stack<DefaultStringBuilder>();
        private const int MAX_ADAPTER_POOL_SIZE = 16;

        // 池操作锁：静态池为跨线程共享栈，Pop/Push/Clear 需原子化（后台线程格式化场景）。
        // 加锁顺序固定 s_AdapterPoolLock → s_PoolLock（AcquireBuilder 内层取 s_PoolLock），防止死锁
        private static readonly object s_AdapterPoolLock = new object();
        private static readonly object s_PoolLock = new object();

        #region 实现方法 [IMPLEMENTATION METHODS]

        /// <summary>
        /// 获取一个字符串构建器适配器（0 GC）。
        /// </summary>
        /// <param name="capacity">初始容量。</param>
        /// <returns>可复用的字符串构建器适配器。</returns>
        /// <remarks>优先从池中获取，回退到创建新实例。</remarks>
        public override IStringBuilder CreateStringBuilder(int capacity = 256)
        {
            // 优先: 从适配器池获取（0GC）
            lock (s_AdapterPoolLock)
            {
                if (s_AdapterPool.Count > 0)
                {
                    var adapter = s_AdapterPool.Pop();
                    adapter.inPool = false;
                    adapter.builder = AcquireBuilder(capacity);
                    return adapter;
                }
            }

            // 回退: 创建新适配器（仅在池空时分配）
            return new DefaultStringBuilder(AcquireBuilder(capacity));
        }

        /// <summary>
        /// 使用适配器构建字符串（简化模式）。
        /// </summary>
        /// <param name="action">构建字符串的操作。</param>
        /// <returns>构建的字符串。</returns>
        public override string GetString(Action<IStringBuilder> action)
        {
            if (action == null) return string.Empty;

            var adapter = CreateStringBuilder();
            try
            {
                action.Invoke(adapter);
                return adapter.ToString();
            }
            finally
            {
                Release(adapter);
            }
        }

        /// <summary>
        /// 清空所有缓存和池。
        /// </summary>
        public override void Clear()
        {
            lock (s_AdapterPoolLock)
            {
                s_Pool.Clear();
                s_AdapterPool.Clear();
            }

            s_CacheStringBuilder = null;
        }

        #endregion

        #region 私有方法 [PRIVATE METHODS]

        /// <summary>
        /// 释放适配器到池中（0 GC）。
        /// </summary>
        /// <param name="adapter">要释放的适配器。</param>
        /// <remarks>委托给 <see cref="DefaultStringBuilder.Dispose"/>，保证 GetString / Format / ToStringAndDispose 所有路径统一走池回收。</remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Release(IStringBuilder adapter)
        {
            (adapter as DefaultStringBuilder)?.Dispose();
        }

        /// <summary>
        /// 将适配器及其内部 StringBuilder 归还池中（0 GC）。
        /// </summary>
        /// <remarks>由 <see cref="DefaultStringBuilder.Dispose"/> 回调，保证适配器与内部 StringBuilder 随 Dispose 一并回收。</remarks>
        internal static void Return(DefaultStringBuilder adapter)
        {
            if (adapter == null) return;

            // 锁内完成 inPool 检查与入池，防同适配器被并发归还导致双重入池
            lock (s_AdapterPoolLock)
            {
                if (adapter.inPool) return;

                ReleaseBuilder(adapter.builder);
                adapter.builder = null;
                adapter.inPool = true;

                // 将适配器存入池中（0GC）
                if (s_AdapterPool.Count < MAX_ADAPTER_POOL_SIZE)
                {
                    s_AdapterPool.Push(adapter);
                }
            }
        }

        /// <summary>
        /// 获取一个 StringBuilder（内部方法）。
        /// </summary>
        private static StringBuilder AcquireBuilder(int capacity = 256)
        {
            // 优先: ThreadStatic 缓存（零分配，单线程最快）
            StringBuilder cached = s_CacheStringBuilder;
            if (cached != null && cached.Capacity >= capacity)
            {
                s_CacheStringBuilder = null;
                cached.Clear();
                return cached;
            }

            // 回退: 多槽池
            lock (s_PoolLock)
            {
                if (s_Pool.Count > 0)
                {
                    var sb = s_Pool.Pop();
                    sb.Clear();
                    if (sb.Capacity < capacity)
                        sb.Capacity = capacity;
                    return sb;
                }
            }

            // 最后: 创建新实例
            return new StringBuilder(capacity);
        }

        /// <summary>
        /// 释放 StringBuilder（内部方法）。
        /// </summary>
        private static void ReleaseBuilder(StringBuilder stringBuilder)
        {
            if (stringBuilder == null) return;

            // 优先: 存入 ThreadStatic 缓存（容量合理时）
            if (stringBuilder.Capacity <= MAX_CACHE_SIZE && s_CacheStringBuilder == null)
            {
                s_CacheStringBuilder = stringBuilder;
                return;
            }

            // 回退: 存入多槽池（容量合理且池未满时）
            lock (s_PoolLock)
            {
                if (stringBuilder.Capacity <= MAX_POOL_CAPACITY && s_Pool.Count < MAX_POOL_SIZE)
                {
                    stringBuilder.Clear();
                    s_Pool.Push(stringBuilder);
                }
            }
        }

        #endregion
    }
}