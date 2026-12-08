using Moirai.Atropos.UI.Controls;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.UGUI.Controls
{
    /// <summary>
    /// UGUI 按钮控件：封装 <see cref="Button"/> 的交互态与点击监听。
    /// </summary>
    public sealed class UGUIButtonView : IButtonView
    {
        /// <summary>目标按钮组件。</summary>
        private readonly Button _button;

        /// <summary>
        /// 构造 UGUI 按钮控件。
        /// </summary>
        /// <param name="button">目标按钮组件。</param>
        public UGUIButtonView(Button button)
        {
            _button = button;
        }

        /// <summary>获取目标按钮组件。</summary>
        public Button Target => _button;

        /// <inheritdoc />
        public bool IsInteractable
        {
            get => _button != null && _button.interactable;
            set
            {
                if (_button != null)
                {
                    _button.interactable = value;
                }
            }
        }

        /// <inheritdoc />
        public void AddClickListener(Action onClick)
        {
            if (_button != null && onClick != null)
            {
                _button.onClick.AddListener(new UnityEngine.Events.UnityAction(onClick));
            }
        }

        /// <inheritdoc />
        public void RemoveClickListener(Action onClick)
        {
            if (_button != null && onClick != null)
            {
                _button.onClick.RemoveListener(new UnityEngine.Events.UnityAction(onClick));
            }
        }
    }
}
