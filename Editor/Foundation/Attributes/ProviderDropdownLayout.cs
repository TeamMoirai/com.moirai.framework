using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// <see cref="ProviderDropdownAttribute"/> 下拉行的列布局，纯几何、不依赖 IMGUI 上下文。对齐
    /// <c>EditorGUI.PrefixLabel</c>：有标签时缩进只落在标签上，控件列恒在标签列之后不随层级移动；
    /// 无标签时缩进落在控件上且只缩左缘。
    /// </summary>
    internal static class ProviderDropdownLayout
    {
        /// <summary>行首展开箭头列宽（容纳 15px 图标 + 两侧留白）。</summary>
        internal const float FOLDOUT_W = 18f;

        /// <summary>标签列与控件列的留白，同 <c>EditorGUI.PrefixLabel</c> 的 <c>kPrefixPaddingRight</c>（internal）。</summary>
        private const float PREFIX_LABEL_GAP = 2f;

        /// <summary>
        /// 算出 <paramref name="position"/> 这一行的箭头列、标签列与控件列；<paramref name="indent"/> 为当前层级缩进像素，
        /// <paramref name="reserveFoldout"/> 为真时行首让出箭头列，否则 <paramref name="arrowRect"/> 零宽。
        /// </summary>
        internal static void LayoutRow(Rect position, float indent, float labelWidth, bool hasLabel, bool reserveFoldout,
            out Rect arrowRect, out Rect labelRect, out Rect fieldRect)
        {
            float arrowW = reserveFoldout ? FOLDOUT_W : 0f;
            arrowRect = new Rect(position.x + indent, position.y, arrowW, position.height);
            if (!hasLabel)
            {
                labelRect = default;
                fieldRect = new Rect(arrowRect.xMax, position.y, position.xMax - arrowRect.xMax, position.height);
                return;
            }

            labelRect = new Rect(arrowRect.xMax, position.y, position.x + labelWidth - arrowRect.xMax, position.height);
            fieldRect = new Rect(position.x + labelWidth + PREFIX_LABEL_GAP, position.y,
                position.width - labelWidth - PREFIX_LABEL_GAP, position.height);
        }
    }
}
