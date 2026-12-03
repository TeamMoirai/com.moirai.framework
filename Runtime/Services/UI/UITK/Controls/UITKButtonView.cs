using System;
using Moirai.Atropos.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.UITK.Controls
{
    /// <summary>
    /// UITK 按钮控件：封装 <see cref="Button"/> 的交互态与点击监听。
    /// </summary>
    public sealed class UITKButtonView : IButtonView
    {
        /// <summary>目标按钮元素。</summary>
        private readonly Button _button;

        /// <summary>
        /// 构造 UITK 按钮控件。
        /// </summary>
        /// <param name="button">目标按钮元素。</param>
        public UITKButtonView(Button button)
        {
            _button = button;
        }

        /// <summary>获取目标按钮元素。</summary>
        public Button Target => _button;

        /// <inheritdoc />
        public bool IsInteractable
        {
            get => _button != null && _button.enabledSelf;
            set
            {
                if (_button != null)
                {
                    _button.SetEnabled(value);
                }
            }
        }

        /// <inheritdoc />
        public void AddClickListener(Action onClick)
        {
            if (_button != null && onClick != null)
            {
                _button.clicked += onClick;
            }
        }

        /// <inheritdoc />
        public void RemoveClickListener(Action onClick)
        {
            if (_button != null && onClick != null)
            {
                _button.clicked -= onClick;
            }
        }
    }
}
