using System;

namespace Moirai.Atropos
{
    /// <summary>
    /// 事件订阅所有者：让 <see cref="SubscriptionHandle"/> 无需引用泛型事件参数即可查询与退订。
    /// </summary>
    internal interface IEventSubscriptionOwner
    {
        /// <summary>指定订阅标识当前是否仍然有效。</summary>
        bool IsSubscribedById(int id);

        /// <summary>按订阅标识退订；实际移除成功返回 true。</summary>
        bool UnsubscribeById(int id);
    }

    /// <summary>
    /// 事件订阅句柄：携带所属通道与订阅标识，支持复制与重复退订幂等。
    /// </summary>
    /// <remarks>
    /// 句柄是纯值类型，不持有堆分配；<see cref="Dispose"/> 与 <see cref="Unsubscribe"/> 仅触发一次真实移除。
    /// 订阅标识单调递增、不复用，陈旧句柄不会误删后续订阅。
    /// </remarks>
    public readonly struct SubscriptionHandle : IEquatable<SubscriptionHandle>, IDisposable
    {
        private readonly IEventSubscriptionOwner _owner;
        private readonly int _id;

        internal SubscriptionHandle(IEventSubscriptionOwner owner, int id)
        {
            _owner = owner;
            _id = id;
        }

        /// <summary>空句柄，不代表任何订阅。</summary>
        public static SubscriptionHandle None => default;

        /// <summary>该订阅当前是否仍然有效。</summary>
        public bool IsValid => _owner != null && _owner.IsSubscribedById(_id);

        /// <summary>
        /// 移除订阅；重复调用或陈旧句柄返回 <c>false</c>，不会误删后续订阅。
        /// </summary>
        public bool Unsubscribe() => _owner != null && _owner.UnsubscribeById(_id);

        /// <inheritdoc />
        public void Dispose() => _ = Unsubscribe();

        /// <inheritdoc />
        public bool Equals(SubscriptionHandle other)
            => ReferenceEquals(_owner, other._owner) && _id == other._id;

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is SubscriptionHandle other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = _owner != null ? _owner.GetHashCode() : 0;
                hash = (hash * 397) ^ _id;
                return hash;
            }
        }

        /// <summary>判断两个句柄是否指向同一订阅。</summary>
        public static bool operator ==(SubscriptionHandle left, SubscriptionHandle right) => left.Equals(right);

        /// <summary>判断两个句柄是否指向不同订阅。</summary>
        public static bool operator !=(SubscriptionHandle left, SubscriptionHandle right) => !left.Equals(right);
    }
}
