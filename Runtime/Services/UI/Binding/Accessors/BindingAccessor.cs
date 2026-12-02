using System;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 泛型绑定访问器：源/目标两侧的读写入口；更新热路径直接委托调用，无反射无装箱。
    /// </summary>
    /// <typeparam name="TOwner">持有方类型。</typeparam>
    /// <typeparam name="TValue">值类型。</typeparam>
    public readonly struct BindingAccessor<TOwner, TValue>
    {
        /// <summary>读委托。</summary>
        public readonly Func<TOwner, TValue> Get;

        /// <summary>写委托。</summary>
        public readonly Action<TOwner, TValue> Set;

        /// <summary>获取访问器是否有效（读写委托齐备）。</summary>
        public bool IsValid => Get != null && Set != null;

        /// <summary>
        /// 构造绑定访问器。
        /// </summary>
        /// <param name="get">读委托。</param>
        /// <param name="set">写委托。</param>
        public BindingAccessor(Func<TOwner, TValue> get, Action<TOwner, TValue> set)
        {
            Get = get;
            Set = set;
        }
    }
}
