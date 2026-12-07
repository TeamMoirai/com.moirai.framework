using System;
using System.Collections.Generic;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 只读可观察属性契约。
    /// </summary>
    /// <typeparam name="T">属性值类型。</typeparam>
    public interface IReadOnlyObservableProperty<T>
    {
        /// <summary>获取当前值。</summary>
        T Value { get; }

        /// <summary>获取当前订阅者数量。</summary>
        int SubscriberCount { get; }

        /// <summary>
        /// 订阅值变更通知。
        /// </summary>
        /// <param name="onChanged">变更回调。</param>
        /// <returns>订阅句柄；Dispose 幂等。</returns>
        IDisposable Subscribe(Action<T> onChanged);
    }

    /// <summary>
    /// 可观察属性：等值去重、泛型直传零装箱、订阅链表通知。
    /// </summary>
    /// <typeparam name="T">属性值类型。</typeparam>
    /// <remarks>
    /// 通知按订阅序逆序执行，允许订阅者在通知期间自摘除（自摘除后不再收到本轮及后续通知）。
    /// </remarks>
    public sealed class ObservableProperty<T> : IReadOnlyObservableProperty<T>, IDisposable
    {
        /// <summary>等值比较器。</summary>
        private readonly EqualityComparer<T> _comparer = EqualityComparer<T>.Default;

        /// <summary>订阅者列表。</summary>
        private readonly List<Action<T>> _listeners = new List<Action<T>>(4);

        /// <summary>当前值。</summary>
        private T _value;

        /// <summary>是否已释放。</summary>
        private bool _disposed;

        /// <summary>
        /// 构造可观察属性。
        /// </summary>
        /// <param name="initialValue">初始值。</param>
        public ObservableProperty(T initialValue = default)
        {
            _value = initialValue;
        }

        /// <inheritdoc />
        public T Value
        {
            get
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException(nameof(ObservableProperty<T>));
                }

                return _value;
            }
            set
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException(nameof(ObservableProperty<T>));
                }

                if (_comparer.Equals(_value, value))
                {
                    return;
                }

                _value = value;
                Notify(value);
            }
        }

        /// <inheritdoc />
        public int SubscriberCount => _listeners.Count;

        /// <inheritdoc />
        public IDisposable Subscribe(Action<T> onChanged)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(ObservableProperty<T>));
            }

            if (onChanged == null)
            {
                throw new ArgumentNullException(nameof(onChanged));
            }

            _listeners.Add(onChanged);
            return new Subscription(this, onChanged);
        }

        /// <summary>
        /// 释放属性：清空全部订阅；后续读写抛出 <see cref="ObjectDisposedException"/>。
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _listeners.Clear();
        }

        /// <summary>
        /// 逆序通知：允许订阅者在通知期间自摘除而不打断其余通知。
        /// </summary>
        /// <param name="value">新值。</param>
        private void Notify(T value)
        {
            for (var i = _listeners.Count - 1; i >= 0; i--)
            {
                if (i >= _listeners.Count)
                {
                    // 通知期间列表缩短：越界槽位已随自摘除处理，跳过。
                    continue;
                }

                _listeners[i](value);
            }
        }

        /// <summary>
        /// 订阅句柄：Dispose 幂等，只在持有者列表移除一次。
        /// </summary>
        private sealed class Subscription : IDisposable
        {
            /// <summary>所属属性。</summary>
            private readonly ObservableProperty<T> _owner;

            /// <summary>订阅回调。</summary>
            private readonly Action<T> _listener;

            /// <summary>是否已退订。</summary>
            private bool _unsubscribed;

            /// <summary>
            /// 构造订阅句柄。
            /// </summary>
            /// <param name="owner">所属属性。</param>
            /// <param name="listener">订阅回调。</param>
            public Subscription(ObservableProperty<T> owner, Action<T> listener)
            {
                _owner = owner;
                _listener = listener;
            }

            /// <summary>
            /// 退订；幂等。
            /// </summary>
            public void Dispose()
            {
                if (_unsubscribed)
                {
                    return;
                }

                _unsubscribed = true;
                _owner._listeners.Remove(_listener);
            }
        }
    }
}
