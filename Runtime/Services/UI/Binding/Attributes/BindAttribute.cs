using System;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 绑定数据流向。
    /// </summary>
    public enum BindingMode : byte
    {
        /// <summary>单向：ViewModel → 视图。</summary>
        OneWay = 0,

        /// <summary>双向：ViewModel ⇄ 视图。</summary>
        TwoWay = 1,

        /// <summary>单次：仅在绑定时写一次视图。</summary>
        OneTime = 2,

        /// <summary>反向单向：视图 → ViewModel。</summary>
        OneWayToSource = 3,
    }

    /// <summary>
    /// 属性绑定特性：把视图控件绑定到 ViewModel 属性；属性名与模式的编译期诊断由绑定源生成器覆盖。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
    public sealed class BindAttribute : Attribute
    {
        /// <summary>获取 ViewModel 属性名。</summary>
        public string PropertyName { get; }

        /// <summary>获取绑定数据流向。</summary>
        public BindingMode Mode { get; }

        /// <summary>获取或设置用于源/目标值转换的强类型转换器类型。</summary>
        public Type ConverterType { get; set; }

        /// <summary>获取或设置是否将字符串源值交给本地化提供器解析。</summary>
        public bool Localized { get; set; }

        /// <summary>
        /// 构造属性绑定特性。
        /// </summary>
        /// <param name="propertyName">ViewModel 属性名；不得为空。</param>
        /// <param name="mode">绑定数据流向。</param>
        /// <param name="converterType">可选转换器类型；必须实现 <see cref="IBindingConverter{TSource, TTarget}"/>。</param>
        /// <param name="localized">是否解析字符串本地化键。</param>
        public BindAttribute(string propertyName, BindingMode mode = BindingMode.OneWay,
            Type converterType = null, bool localized = false)
        {
            if (string.IsNullOrEmpty(propertyName))
            {
                throw new ArgumentException("UIBIND001: 绑定属性名不得为空。", nameof(propertyName));
            }

            PropertyName = propertyName;
            Mode = mode;
            ConverterType = converterType;
            Localized = localized;
        }
    }
}
