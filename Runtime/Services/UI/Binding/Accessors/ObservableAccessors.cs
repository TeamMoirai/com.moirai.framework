using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 可观察属性访问器族：按值类型共享同一份读写访问器（源侧固定读写 <c>ObservableProperty.Value</c>）。
    /// </summary>
    /// <typeparam name="T">值类型。</typeparam>
    public static class ObservableAccessors<T>
    {
        /// <summary>共享访问器：读即取 <see cref="ObservableProperty{T}.Value"/>，写直塞。</summary>
        public static readonly BindingAccessor<ObservableProperty<T>, T> Instance =
            new BindingAccessor<ObservableProperty<T>, T>(property => property.Value, (property, value) => property.Value = value);

        /// <summary>只读访问器：仅读取，用于单向到源等受限场景。</summary>
        public static readonly BindingAccessor<ObservableProperty<T>, T> ReadOnly =
            new BindingAccessor<ObservableProperty<T>, T>(property => property.Value, null);
    }
}
