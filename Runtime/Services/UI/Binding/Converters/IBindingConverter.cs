namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 强类型绑定转换器：正向写视图，反向写 ViewModel。
    /// </summary>
    /// <typeparam name="TSource">ViewModel 源值类型。</typeparam>
    /// <typeparam name="TTarget">视图目标值类型。</typeparam>
    public interface IBindingConverter<TSource, TTarget>
    {
        /// <summary>
        /// 将 ViewModel 值转换为视图值。
        /// </summary>
        TTarget Convert(TSource value);

        /// <summary>
        /// 将视图值转换回 ViewModel 值。
        /// </summary>
        TSource ConvertBack(TTarget value);
    }
}
