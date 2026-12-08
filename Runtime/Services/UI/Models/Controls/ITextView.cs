namespace Moirai.Atropos.UI.Controls
{
    /// <summary>
    /// 文本控件契约：各后端的文本控件实现。
    /// </summary>
    public interface ITextView
    {
        /// <summary>
        /// 设置文本内容；与当前值等值时后端可跳过写入。
        /// </summary>
        /// <param name="value">文本内容。</param>
        void SetText(string value);
    }
}
