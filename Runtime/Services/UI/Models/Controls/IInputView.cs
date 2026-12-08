using System;

namespace Moirai.Atropos.UI.Controls
{
    /// <summary>
    /// 输入控件契约：各后端的文本输入控件实现。
    /// </summary>
    public interface IInputView
    {
        /// <summary>获取或设置输入内容；视图侧写入不触发值变更回调。</summary>
        string Value { get; set; }

        /// <summary>获取输入是否可交互。</summary>
        bool IsInteractable { get; set; }

        /// <summary>
        /// 注册值变更回调（用户输入驱动）。
        /// </summary>
        /// <param name="onChanged">值变更回调。</param>
        void AddValueChangedListener(Action<string> onChanged);

        /// <summary>
        /// 移除值变更回调。
        /// </summary>
        /// <param name="onChanged">值变更回调。</param>
        void RemoveValueChangedListener(Action<string> onChanged);
    }
}
