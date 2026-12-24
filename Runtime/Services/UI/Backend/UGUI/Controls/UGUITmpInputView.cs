#if (TEXT_MESH_PRO_INSTALLED || UNITY_UGUI2_INSTALLED)
using System;
using TMPro;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Atropos.UI.UGUI.Controls
{
    /// <summary>
    /// UGUI TMP 输入控件：封装 <see cref="TMP_InputField"/> 的文本与值变更监听。
    /// </summary>
    /// <remarks>视图侧写入 <see cref="Value"/> 不触发值变更回调（先摘监听再写）。</remarks>
    public sealed class UGUITmpInputView : IInputView
    {
        /// <summary>目标输入组件。</summary>
        private readonly TMP_InputField _inputField;

        /// <summary>
        /// 构造 UGUI TMP 输入控件。
        /// </summary>
        /// <param name="inputField">目标输入组件。</param>
        public UGUITmpInputView(TMP_InputField inputField)
        {
            _inputField = inputField;
        }

        /// <summary>获取目标输入组件。</summary>
        public TMP_InputField Target => _inputField;

        /// <inheritdoc />
        public string Value
        {
            get => _inputField != null ? _inputField.text : string.Empty;
            set
            {
                if (_inputField == null)
                {
                    return;
                }

                if (string.Equals(_inputField.text, value, StringComparison.Ordinal))
                {
                    return;
                }

                _inputField.text = value;
            }
        }

        /// <inheritdoc />
        public bool IsInteractable
        {
            get => _inputField != null && _inputField.interactable;
            set
            {
                if (_inputField != null)
                {
                    _inputField.interactable = value;
                }
            }
        }

        /// <inheritdoc />
        public void AddValueChangedListener(Action<string> onChanged)
        {
            if (_inputField != null && onChanged != null)
            {
                _inputField.onValueChanged.AddListener(new UnityEngine.Events.UnityAction<string>(onChanged));
            }
        }

        /// <inheritdoc />
        public void RemoveValueChangedListener(Action<string> onChanged)
        {
            if (_inputField != null && onChanged != null)
            {
                _inputField.onValueChanged.RemoveListener(new UnityEngine.Events.UnityAction<string>(onChanged));
            }
        }
    }
}
#endif
