using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// 等级 → 展示文本转换器：源 int，目标 ITextView 需要的 string。
    /// </summary>
    /// <remarks>
    /// 绑定生成器要求转换器实现匹配源/目标类型的 <see cref="IBindingConverter{TSource,TTarget}"/>
    /// 并提供公共无参构造（UIBINDG007/UIBINDG008）。
    /// </remarks>
    public sealed class IntToLevelTextConverter : IBindingConverter<int, string>
    {
        /// <summary>等级文本格式。</summary>
        private const string FORMAT = "Lv.{0}";

        /// <inheritdoc />
        public string Convert(int source)
        {
            return string.Format(FORMAT, source);
        }

        /// <inheritdoc />
        /// <remarks>仅双向绑定才会回调；等级展示为 OneWay，此处按逆语义提供解析兜底。</remarks>
        public int ConvertBack(string target)
        {
            return int.TryParse(target?.Replace("Lv.", string.Empty), out var value) ? value : 0;
        }
    }

    /// <summary>
    /// 生命值 → 展示文本转换器。
    /// </summary>
    public sealed class IntToHpTextConverter : IBindingConverter<int, string>
    {
        /// <summary>生命值文本格式。</summary>
        private const string FORMAT = "HP {0}/100";

        /// <inheritdoc />
        public string Convert(int source)
        {
            return string.Format(FORMAT, source);
        }

        /// <inheritdoc />
        /// <remarks>仅双向绑定才会回调；生命值展示为 OneWay，此处按逆语义提供解析兜底。</remarks>
        public int ConvertBack(string target)
        {
            return int.TryParse(target, out var value) ? value : 0;
        }
    }
}
