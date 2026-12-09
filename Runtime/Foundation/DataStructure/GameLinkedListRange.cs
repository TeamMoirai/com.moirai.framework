using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;

namespace Moirai.Atropos
{
    /// <summary>
    /// 游戏框架链表范围。
    /// </summary>
    /// <typeparam name="T">指定链表范围的元素类型。</typeparam>
    [StructLayout(LayoutKind.Auto)]
    public readonly struct GameLinkedListRange<T> : IEnumerable<T>, IEnumerable
    {
        private readonly LinkedListNode<T> _first;
        private readonly LinkedListNode<T> _terminal;

        /// <summary>
        /// 初始化游戏框架链表范围的新实例。
        /// </summary>
        /// <param name="first">链表范围的开始结点。</param>
        /// <param name="terminal">链表范围的终结标记结点。</param>
        public GameLinkedListRange(LinkedListNode<T> first, LinkedListNode<T> terminal)
        {
            if (first == null || terminal == null || first == terminal)
            {
                throw new GameException("Range is invalid.");
            }

            _first = first;
            _terminal = terminal;
        }

        /// <summary>获取链表范围是否有效。</summary>
        public bool IsValid => _first != null && _terminal != null && _first != _terminal;

        /// <summary>获取链表范围的开始结点。</summary>
        public LinkedListNode<T> First => _first;

        /// <summary>获取链表范围的终结标记结点。</summary>
        public LinkedListNode<T> Terminal => _terminal;

        /// <summary>获取链表范围的结点数量。</summary>
        /// <remarks>O(n) 全段走查，区间视图无计数缓存，勿在每帧热路径当作廉价属性读取。</remarks>
        public int Count
        {
            get
            {
                if (!IsValid)
                {
                    return 0;
                }

                int count = 0;
                for (LinkedListNode<T> current = _first; current != null && current != _terminal; current = current.Next)
                {
                    count++;
                }

                return count;
            }
        }

        /// <summary>
        /// 检查是否包含指定值。
        /// </summary>
        /// <param name="value">要检查的值。</param>
        /// <returns>是否包含指定值。</returns>
        public bool Contains(T value)
        {
            for (LinkedListNode<T> current = _first; current != null && current != _terminal; current = current.Next)
            {
                if (current.Value.Equals(value))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 返回循环访问集合的枚举数。
        /// </summary>
        /// <returns>循环访问集合的枚举数。</returns>
        public Enumerator GetEnumerator()
        {
            return new Enumerator(this);
        }

        /// <summary>
        /// 返回循环访问集合的枚举数。
        /// </summary>
        /// <returns>循环访问集合的枚举数。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [SuppressMessage("Performance", "MA6000", Justification = "非泛型 IEnumerable/IEnumerator 接口契约，枚举器装箱为契约固有开销")]
        IEnumerator<T> IEnumerable<T>.GetEnumerator()
        {
            return GetEnumerator();
        }

        /// <summary>
        /// 返回循环访问集合的枚举数。
        /// </summary>
        /// <returns>循环访问集合的枚举数。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [SuppressMessage("Performance", "MA6000", Justification = "非泛型 IEnumerable/IEnumerator 接口契约，枚举器装箱为契约固有开销")]
        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        /// <summary>
        /// 循环访问集合的枚举数。
        /// </summary>
        [StructLayout(LayoutKind.Auto)]
        public struct Enumerator : IEnumerator<T>, IEnumerator
        {
            private readonly GameLinkedListRange<T> _gameLinkedListRange;
            private LinkedListNode<T> _current;
            private T _currentValue;

            internal Enumerator(GameLinkedListRange<T> range)
            {
                if (!range.IsValid)
                {
                    throw new GameException("Range is invalid.");
                }

                _gameLinkedListRange = range;
                _current = _gameLinkedListRange._first;
                _currentValue = default(T);
            }

            /// <summary>获取当前结点。</summary>
            public T Current => _currentValue;

            /// <summary>获取当前的枚举数。</summary>
            object IEnumerator.Current => _currentValue;

            /// <summary>
            /// 清理枚举数。
            /// </summary>
            public void Dispose()
            {
            }

            /// <summary>
            /// 获取下一个结点。
            /// </summary>
            /// <returns>返回下一个结点。</returns>
            public bool MoveNext()
            {
                if (_current == null || _current == _gameLinkedListRange._terminal)
                {
                    return false;
                }

                _currentValue = _current.Value;
                _current = _current.Next;
                return true;
            }

            /// <summary>
            /// 重置枚举数。
            /// </summary>
            void IEnumerator.Reset()
            {
                _current = _gameLinkedListRange._first;
                _currentValue = default(T);
            }
        }
    }
}
