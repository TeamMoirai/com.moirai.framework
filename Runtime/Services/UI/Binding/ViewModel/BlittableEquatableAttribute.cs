using System;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 标记可按字节比较的值类型：无引用字段、无填充字节，且字节相等与业务相等语义完全一致。
    /// </summary>
    /// <remarks>
    /// 仅对未实现 <see cref="IEquatable{T}"/> 的无引用结构体生效，允许 <see cref="ObservableProperty{T}"/>
    /// 走零装箱按位比较。含浮点字段时须自行保证 <c>-0.0</c> 与 <c>+0.0</c> 的语义符合预期；
    /// 更推荐直接实现 <see cref="IEquatable{T}"/>——既零装箱，又不依赖结构体内存布局。
    /// </remarks>
    [AttributeUsage(AttributeTargets.Struct, Inherited = false)]
    public sealed class BlittableEquatableAttribute : Attribute
    {
    }
}
