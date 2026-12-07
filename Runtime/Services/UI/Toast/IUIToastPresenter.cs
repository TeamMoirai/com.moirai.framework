using System;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// Toast 上屏载荷：句柄、合并键、文案、层级与时长。
    /// </summary>
    public readonly struct UIToastVisual
    {
        /// <summary>获取 Toast 句柄（DismissToast 用）。</summary>
        public int Id { get; }

        /// <summary>获取合并键；空为独立 Toast。</summary>
        public string Key { get; }

        /// <summary>获取文案（已本地化）。</summary>
        public string Text { get; }

        /// <summary>获取目标层级。</summary>
        public EUILayer Layer { get; }

        /// <summary>获取展示时长（unscaled 秒）。</summary>
        public float Duration { get; }

        /// <summary>
        /// 构造上屏载荷。
        /// </summary>
        /// <param name="id">Toast 句柄。</param>
        /// <param name="key">合并键。</param>
        /// <param name="text">文案。</param>
        /// <param name="layer">层级。</param>
        /// <param name="duration">时长。</param>
        public UIToastVisual(int id, string key, string text, EUILayer layer, float duration)
        {
            Id = id;
            Key = key;
            Text = text;
            Layer = layer;
            Duration = duration;
        }
    }

    /// <summary>
    /// Toast 展示器能力缝：视觉呈现由应用/Samples 提供，Core 无视觉资源。
    /// </summary>
    /// <remarks>
    /// 同 Id 二次 <see cref="ShowToast"/> 为刷新（合并/文本更新）；未注入时服务为空操作。
    /// </remarks>
    public interface IUIToastPresenter
    {
        /// <summary>
        /// 上屏或刷新一个 Toast。
        /// </summary>
        /// <param name="toast">上屏载荷。</param>
        void ShowToast(UIToastVisual toast);

        /// <summary>
        /// 收起一个 Toast；句柄未命中为空操作。
        /// </summary>
        /// <param name="toastId">Toast 句柄。</param>
        void DismissToast(int toastId);
    }
}
