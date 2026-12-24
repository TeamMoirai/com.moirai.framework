#if (TEXT_MESH_PRO_INSTALLED || UNITY_UGUI2_INSTALLED)
using Moirai.Atropos.UI.Controls;
using UnityEngine;
using TMPro;

namespace Moirai.Atropos.UI.UGUI.Controls
{
    /// <summary>
    /// TMP 文本控件：封装 <see cref="TMP_Text"/>，等值跳过写入。
    /// </summary>
    public sealed class UGUITmpTextView : ITextView
    {
        /// <summary>目标文本组件。</summary>
        private readonly TMP_Text _text;

        /// <summary>
        /// 构造 TMP 文本控件。
        /// </summary>
        /// <param name="text">目标文本组件。</param>
        public UGUITmpTextView(TMP_Text text)
        {
            _text = text;
        }

        /// <summary>获取目标文本组件。</summary>
        public TMP_Text Target => _text;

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
#endif
