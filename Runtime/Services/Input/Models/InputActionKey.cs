using System;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入动作查询键：分组加名称的值类型组合键。
    /// </summary>
    /// <remarks>
    /// 字典散列与相等比较直接作用于两个字符串引用，查询热路径零分配；仅在缓存未命中解析时才合成全限定名字符串。 <br />
    /// <c>default</c> 结构体同样可安全读取与散列，不抛出空引用异常。
    /// </remarks>
    internal readonly struct InputActionKey : IEquatable<InputActionKey>
    {
        private readonly string _group;
        private readonly string _name;

        /// <summary>动作分组名（空串表示未指定分组）。</summary>
        public string Group => _group;

        /// <summary>动作名。</summary>
        public string Name => _name;

        /// <summary>
        /// 以分组与名称创建动作查询键（null 归一为空串）。
        /// </summary>
        /// <param name="group">动作分组名。</param>
        /// <param name="name">动作名。</param>
        public InputActionKey(string group, string name)
        {
            _group = group ?? string.Empty;
            _name = name ?? string.Empty;
        }

        /// <summary>是否为全限定查询（分组非空）。</summary>
        public bool HasGroup => _group != null && _group.Length != 0;

        /// <summary>
        /// 合成 "Group/Name" 全限定名（仅缓存未命中路径调用，禁止用于热路径）。
        /// </summary>
        /// <returns>分组非空时为 "Group/Name"，否则为动作名。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public string ToFullName()
        {
            return HasGroup ? string.Concat(_group, "/", _name) : (_name ?? string.Empty);
        }

        /// <summary>
        /// 按序数相等比较两个动作查询键。
        /// </summary>
        /// <param name="other">待比较键。</param>
        /// <returns>分组与名称均序数相等时为 true。</returns>
        public bool Equals(InputActionKey other)
        {
            return string.Equals(_group, other._group, StringComparison.Ordinal) &&
                   string.Equals(_name, other._name, StringComparison.Ordinal);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is InputActionKey other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                int groupHash = _group != null ? StringComparer.Ordinal.GetHashCode(_group) : 0;
                int nameHash = _name != null ? StringComparer.Ordinal.GetHashCode(_name) : 0;
                return (groupHash * 397) ^ nameHash;
            }
        }
    }
}
