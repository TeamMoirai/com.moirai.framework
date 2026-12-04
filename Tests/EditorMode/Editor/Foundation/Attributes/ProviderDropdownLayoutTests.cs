using NUnit.Framework;
using UnityEngine;
using ProviderLayout = Moirai.Atropos.ProviderDropdownLayout;

namespace Foundation.Attributes
{
    /// <summary>
    /// ProviderDropdown 下拉行的列布局用例：只测纯几何，不碰 IMGUI。
    /// </summary>
    internal sealed class ProviderDropdownLayoutTests
    {
        private const float INDENT_PER_LEVEL = 15f; // EditorGUI.indentLevel 每级像素
        private const float LABEL_WIDTH = 135f;
        private const float PREFIX_LABEL_GAP = 2f; // EditorGUI.PrefixLabel 标签列与控件列的留白

        private static readonly Rect s_Row = new Rect(20f, 40f, 320f, 18f);

        /// <summary>
        /// 有标签的行对齐 <c>EditorGUI.PrefixLabel</c>：层级缩进只落在标签上，控件列恒在标签列之后不动。
        /// </summary>
        [TestCase(0f, true)]
        [TestCase(INDENT_PER_LEVEL, true)]
        [TestCase(INDENT_PER_LEVEL * 2f, true)]
        [TestCase(INDENT_PER_LEVEL, false)]
        public void LayoutRow_Labeled_IndentMovesLabelButNotField(float indent, bool reserveFoldout)
        {
            ProviderLayout.LayoutRow(s_Row, indent, LABEL_WIDTH, true, reserveFoldout,
                out Rect arrowRect, out Rect labelRect, out Rect fieldRect);

            Assert.AreEqual(s_Row.x + indent, arrowRect.x, "箭头随层级缩进");
            Assert.AreEqual(arrowRect.xMax, labelRect.x, "字段名紧随箭头列");
            Assert.AreEqual(s_Row.x + LABEL_WIDTH, labelRect.xMax, "标签列右缘不随层级移动");
            Assert.AreEqual(s_Row.x + LABEL_WIDTH + PREFIX_LABEL_GAP, fieldRect.x, "控件列与 PrefixLabel 同位，不随层级缩进");
            Assert.AreEqual(s_Row.xMax, fieldRect.xMax);
        }

        /// <summary>
        /// 无标签的行没有可缩进的字段名，缩进落在控件上，且只缩左缘。
        /// </summary>
        [Test]
        public void LayoutRow_Unlabeled_IndentMovesLeftEdgeOfFieldOnly()
        {
            ProviderLayout.LayoutRow(s_Row, INDENT_PER_LEVEL, LABEL_WIDTH, false, true,
                out Rect arrowRect, out _, out Rect fieldRect);

            Assert.AreEqual(s_Row.x + INDENT_PER_LEVEL, arrowRect.x);
            Assert.AreEqual(arrowRect.xMax, fieldRect.x, "控件自箭头列之后起排");
            Assert.AreEqual(s_Row.xMax, fieldRect.xMax, "右缘不缩进");
        }
    }
}
