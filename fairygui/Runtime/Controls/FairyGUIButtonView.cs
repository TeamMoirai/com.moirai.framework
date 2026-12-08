using System;
using System.Collections.Generic;
using FairyGUI;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Plugin.FairyGUI.Controls
{
    /// <summary>
    /// FairyGUI 按钮控件：封装 <see cref="GButton"/> 的点击与交互态。
    /// </summary>
    public sealed class FairyGUIButtonView : IButtonView
    {
        /// <summary>目标按钮组件。</summary>
        private readonly GButton _button;

        /// <summary>契约回调到 FairyGUI 事件回调的映射。</summary>
        private readonly Dictionary<Action, EventCallback0> _wrappers =
            new Dictionary<Action, EventCallback0>();

        /// <summary>
        /// 构造按钮控件。
        /// </summary>
        /// <param name="button">目标按钮组件。</param>
        public FairyGUIButtonView(GButton button)
        {
            _button = button;
        }

        /// <summary>获取目标按钮组件。</summary>
        public GButton Target => _button;

        /// <inheritdoc />
        public bool IsInteractable
        {
            get => _button != null && _button.enabled && _button.touchable;
            set
            {
                if (_button == null)
                {
                    return;
                }

                _button.enabled = value;
                _button.touchable = value;
            }
        }

        /// <inheritdoc />
        public void AddClickListener(Action onClick)
        {
            if (_button == null || onClick == null || _wrappers.ContainsKey(onClick))
            {
                return;
            }

            EventCallback0 wrapper = () => onClick();
            _wrappers[onClick] = wrapper;
            _button.onClick.Add(wrapper);
        }

        /// <inheritdoc />
        public void RemoveClickListener(Action onClick)
        {
            if (_button == null || onClick == null || !_wrappers.TryGetValue(onClick, out var wrapper))
            {
                return;
            }

            _button.onClick.Remove(wrapper);
            _wrappers.Remove(onClick);
        }
    }
}
