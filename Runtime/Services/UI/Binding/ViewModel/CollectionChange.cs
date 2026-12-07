using System;
using System.Collections.Generic;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 一次集合结构化变更：类别、新旧索引与新旧项快照。
    /// </summary>
    /// <typeparam name="T">项类型。</typeparam>
    /// <remarks>
    /// 单次变更使用只读快照；批量快照复用池化 <see cref="List{T}"/>，通知完成后归还——
    /// 处理器只在通知同步窗口内读取快照，归还后的快照不可再持有。
    /// </remarks>
    public readonly struct CollectionChange<T>
    {
        /// <summary>变更类别。</summary>
        public readonly ECollectionChangeType Type;

        /// <summary>新项索引；无新项为 -1。</summary>
        public readonly int NewIndex;

        /// <summary>旧项索引；无旧项为 -1。</summary>
        public readonly int OldIndex;

        /// <summary>新项快照；无新项为 <c>null</c>。</summary>
        public readonly IReadOnlyList<T> NewItems;

        /// <summary>旧项快照；无旧项为 <c>null</c>。</summary>
        public readonly IReadOnlyList<T> OldItems;

        /// <summary>
        /// 构造集合变更。
        /// </summary>
        /// <param name="type">变更类别。</param>
        /// <param name="newIndex">新项索引。</param>
        /// <param name="oldIndex">旧项索引。</param>
        /// <param name="newItems">新项快照。</param>
        /// <param name="oldItems">旧项快照。</param>
        public CollectionChange(ECollectionChangeType type, int newIndex, int oldIndex,
            IReadOnlyList<T> newItems, IReadOnlyList<T> oldItems)
        {
            Type = type;
            NewIndex = newIndex;
            OldIndex = oldIndex;
            NewItems = newItems;
            OldItems = oldItems;
        }
    }

    /// <summary>
    /// 变更快照池：按闭合泛型类型共享，主线程契约。
    /// </summary>
    /// <typeparam name="T">项类型。</typeparam>
    internal static class CollectionChangePool<T>
    {
        /// <summary>快照池。</summary>
        private static readonly Stack<List<T>> s_Pool = new Stack<List<T>>(8);

        /// <summary>
        /// 取一份快照列表。
        /// </summary>
        /// <returns>空快照列表。</returns>
        public static List<T> Rent()
        {
            return s_Pool.Count > 0 ? s_Pool.Pop() : new List<T>(8);
        }

        /// <summary>
        /// 归还快照列表。
        /// </summary>
        /// <param name="snapshot">待归还快照。</param>
        public static void Return(List<T> snapshot)
        {
            if (snapshot == null)
            {
                return;
            }

            snapshot.Clear();
            if (s_Pool.Count < 16)
            {
                s_Pool.Push(snapshot);
            }
        }
    }
}
