using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Atropos.UI.UITK.Controls
{
    /// <summary>
    /// UITK 输入控件：封装 <see cref="TextField"/> 的文本与值变更监听。
    /// </summary>
    /// <remarks>视图侧写入 <see cref="Value"/> 不触发值变更回调（SetValueWithoutNotify）。</remarks>
    public sealed class UITKInputView : IInputView
    {
        /// <summary>目标输入元素。</summary>
        private readonly TextField _textField;

        /// <summary>契约回调到 UITK 事件包装的映射（支持逐回调退订）。</summary>
        private readonly Dictionary<Action<string>, EventCallback<ChangeEvent<string>>> _wrappers =
            new Dictionary<Action<string>, EventCallback<ChangeEvent<string>>>();

        /// <summary>
        /// 构造 UITK 输入控件。
        /// </summary>
        /// <param name="textField">目标输入元素。</param>
        public UITKInputView(TextField textField)
        {
            _textField = textField;
        }

        /// <summary>获取目标输入元素。</summary>
        public TextField Target => _textField;

        /// <inheritdoc />
        public string Value
        {
            get => _textField != null ? _textField.value : string.Empty;
            set
            {
                if (_textField == null || string.Equals(_textField.value, value, StringComparison.Ordinal))
                {
                    return;
                }

                _textField.SetValueWithoutNotify(value);
            }
        }

        /// <inheritdoc />
        public bool IsInteractable
        {
            get => _textField != null && _textField.enabledSelf;
            set
            {
                if (_textField != null)
                {
                    _textField.SetEnabled(value);
                }
            }
        }

        /// <inheritdoc />
        public void AddValueChangedListener(Action<string> onChanged)
        {
            if (_textField == null || onChanged == null || _wrappers.ContainsKey(onChanged))
            {
                return;
            }

            EventCallback<ChangeEvent<string>> wrapper = _ => onChanged(_textField.value);
            _wrappers[onChanged] = wrapper;
            _textField.RegisterValueChangedCallback(wrapper);
        }

        /// <inheritdoc />
        public void RemoveValueChangedListener(Action<string> onChanged)
        {
            if (_textField == null || onChanged == null || !_wrappers.TryGetValue(onChanged, out var wrapper))
            {
                return;
            }

            _textField.UnregisterValueChangedCallback(wrapper);
            _wrappers.Remove(onChanged);
        }
    }
}
