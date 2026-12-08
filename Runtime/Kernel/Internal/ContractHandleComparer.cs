using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos
{
    /// <summary>
    /// 以 <see cref="RuntimeTypeHandle.Value"/>（类型句柄指针）判定契约键相等性的比较器。
    /// </summary>
    /// <remarks>
    /// 契约解析是注册、注销与跨作用域绑定维护的热点路径：显式给出指针相等与指针哈希，取键语义不寄托在 <see cref="RuntimeTypeHandle"/> 各运行时实现自身的哈希策略上。
    /// </remarks>
    internal sealed class ContractHandleComparer : IEqualityComparer<RuntimeTypeHandle>
    {
        /// <summary>获取比较器单例实例。</summary>
        public static readonly ContractHandleComparer Instance = new ContractHandleComparer();

        private ContractHandleComparer() { }

        /// <summary>
        /// 按类型句柄指针判断两个契约键是否同型。
        /// </summary>
        /// <param name="x">待比较的第一个句柄。</param>
        /// <param name="y">待比较的第二个句柄。</param>
        /// <returns>句柄指向同一类型返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(RuntimeTypeHandle x, RuntimeTypeHandle y) => x.Value == y.Value;

        /// <summary>
        /// 取类型句柄指针的哈希码。
        /// </summary>
        /// <param name="obj">待计算哈希码的句柄。</param>
        /// <returns>句柄指针的哈希码。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int GetHashCode(RuntimeTypeHandle obj) => obj.Value.GetHashCode();
    }
}
