using System;
using System.Collections.Generic;
using FairyGUI;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Plugin.FairyGUI.Controls
{
    /// <summary>
    /// FairyGUI 输入控件：封装 <see cref="GTextInput"/>。
    /// </summary>
    /// <remarks>视图侧写入不触发值变更回调。</remarks>
    public sealed class FairyGUIInputView : IInputView
    {
        /// <summary>目标输入组件。</summary>
        private readonly GTextInput _input;

        /// <summary>契约回调到 FairyGUI 事件回调的映射。</summary>
        private readonly Dictionary<Action<string>, EventCallback0> _wrappers =
            new Dictionary<Action<string>, EventCallback0>();

        /// <summary>视图侧写入标记。</summary>
        private bool _isSettingValue;

        /// <summary>
        /// 构造输入控件。
        /// </summary>
        /// <param name="input">目标输入组件。</param>
        public FairyGUIInputView(GTextInput input)
        {
            _input = input;
        }

        /// <summary>获取目标输入组件。</summary>
        public GTextInput Target => _input;

        /// <inheritdoc />
        public string Value
        {
            get => _input != null ? _input.text : string.Empty;
            set
            {
                if (_input == null || _input.text == value)
                {
                    return;
                }

                _isSettingValue = true;
                try
                {
                    _input.text = value;
                }
                finally
                {
                    _isSettingValue = false;
                }
            }
        }

        /// <inheritdoc />
        public bool IsInteractable
        {
            get => _input != null && _input.editable;
            set
            {
                if (_input != null)
                {
                    _input.editable = value;
                }
            }
        }

        /// <inheritdoc />
        public void AddValueChangedListener(Action<string> onChanged)
        {
            if (_input == null || onChanged == null || _wrappers.ContainsKey(onChanged))
            {
                return;
            }

            EventCallback0 wrapper = () =>
            {
                if (!_isSettingValue)
                {
                    onChanged(_input.text);
                }
            };
            _wrappers[onChanged] = wrapper;
            _input.onChanged.Add(wrapper);
        }

        /// <inheritdoc />
        public void RemoveValueChangedListener(Action<string> onChanged)
        {
            if (_input == null || onChanged == null || !_wrappers.TryGetValue(onChanged, out var wrapper))
            {
                return;
            }

            _input.onChanged.Remove(wrapper);
            _wrappers.Remove(onChanged);
        }
    }
}
