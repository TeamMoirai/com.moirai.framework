using System;

namespace Moirai.Atropos.UI.Controls
{
    /// <summary>
    /// 按钮控件契约：各后端的按钮控件实现。
    /// </summary>
    public interface IButtonView
    {
        /// <summary>获取按钮是否可交互。</summary>
        bool IsInteractable { get; set; }

        /// <summary>
        /// 注册点击回调；重复注册同一回调由后端决定去重口径。
        /// </summary>
        /// <param name="onClick">点击回调。</param>
        void AddClickListener(Action onClick);

        /// <summary>
        /// 移除点击回调。
        /// </summary>
        /// <param name="onClick">点击回调。</param>
        void RemoveClickListener(Action onClick);
    }
}
