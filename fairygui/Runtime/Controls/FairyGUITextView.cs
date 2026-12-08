using FairyGUI;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Plugin.FairyGUI.Controls
{
    /// <summary>
    /// FairyGUI 文本控件：封装 <see cref="GTextField"/>。
    /// </summary>
    public sealed class FairyGUITextView : ITextView
    {
        /// <summary>目标文本组件。</summary>
        private readonly GTextField _text;

        /// <summary>
        /// 构造文本控件。
        /// </summary>
        /// <param name="text">目标文本组件。</param>
        public FairyGUITextView(GTextField text)
        {
            _text = text;
        }

        /// <summary>获取目标文本组件。</summary>
        public GTextField Target => _text;

        /// <inheritdoc />
        public void SetText(string value)
        {
            if (_text != null && _text.text != value)
            {
                _text.text = value;
            }
        }
    }
}
