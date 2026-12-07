using System;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// DismissAll 作用域。
    /// </summary>
    public enum EUIToastDismissScope : byte
    {
        /// <summary>清空全部在屏与排队 Toast。</summary>
        Screen = 0,

        /// <summary>仅清空指定层级的 Toast。</summary>
        Layer = 1,

        /// <summary>仅清空指定 Owner 的 Toast。</summary>
        Owner = 2,
    }

    /// <summary>
    /// Toast 请求：已本地化文案、时长、优先级、层级、合并键与 Owner。
    /// </summary>
    /// <remarks>
    /// 文案为已本地化文本（本地化解析由调用方构造前完成）；不抢焦点、不进页面历史。
    /// </remarks>
    public sealed class UIToastRequest
    {
        /// <summary>获取合并键；空表示不合并（每次独立展示）。</summary>
        public string Key { get; }

        /// <summary>获取文案（已本地化）。</summary>
        public string Text { get; }

        /// <summary>获取展示时长（unscaled 秒）；不大于 0 取默认时长。</summary>
        public float Duration { get; }

        /// <summary>获取优先级；同屏满时高者优先挤占低者。</summary>
        public int Priority { get; }

        /// <summary>获取目标层级（DismissAll(Layer) 作用域用）。</summary>
        public EUILayer Layer { get; }

        /// <summary>获取 Owner（DismissAll(Owner) 作用域用）。</summary>
        public object Owner { get; }

        /// <summary>
        /// 构造 Toast 请求。
        /// </summary>
        /// <param name="text">文案（已本地化）。</param>
        /// <param name="key">合并键；空不合并。</param>
        /// <param name="duration">展示时长（unscaled 秒）；不大于 0 取默认。</param>
        /// <param name="priority">优先级。</param>
        /// <param name="layer">目标层级。</param>
        /// <param name="owner">Owner。</param>
        public UIToastRequest(string text, string key = null, float duration = 0f, int priority = 0,
            EUILayer layer = EUILayer.Tips, object owner = null)
        {
            Text = text;
            Key = key;
            Duration = duration;
            Priority = priority;
            Layer = layer;
            Owner = owner;
        }
    }
}
