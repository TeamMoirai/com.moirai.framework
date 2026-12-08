using Moirai.Atropos.UI.Controls;
using UnityEngine;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.UGUI.Controls
{
    /// <summary>
    /// UGUI 文本控件：封装 <see cref="Text"/>，等值跳过写入。
    /// </summary>
    public sealed class UGUITextView : ITextView
    {
        /// <summary>目标文本组件。</summary>
        private readonly Text _text;

        /// <summary>
        /// 构造 UGUI 文本控件。
        /// </summary>
        /// <param name="text">目标文本组件。</param>
        public UGUITextView(Text text)
        {
            _text = text;
        }

        /// <summary>获取目标文本组件。</summary>
        public Text Target => _text;

        /// <inheritdoc />
        public void SetText(string value)
        {
            if (_text != null && !string.Equals(_text.text, value, System.StringComparison.Ordinal))
            {
                _text.text = value;
            }
        }
    }
}
