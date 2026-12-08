using Moirai.Atropos.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.UITK.Controls
{
    /// <summary>
    /// UITK 文本控件：封装 <see cref="Label"/>，等值跳过写入。
    /// </summary>
    public sealed class UITKTextView : ITextView
    {
        /// <summary>目标标签元素。</summary>
        private readonly Label _label;

        /// <summary>
        /// 构造 UITK 文本控件。
        /// </summary>
        /// <param name="label">目标标签元素。</param>
        public UITKTextView(Label label)
        {
            _label = label;
        }

        /// <summary>获取目标标签元素。</summary>
        public Label Target => _label;

        /// <inheritdoc />
        public void SetText(string value)
        {
            if (_label != null && !string.Equals(_label.text, value, System.StringComparison.Ordinal))
            {
                _label.text = value;
            }
        }
    }
}
