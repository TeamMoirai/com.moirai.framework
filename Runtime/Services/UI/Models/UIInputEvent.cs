namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 输入事件类别。
    /// </summary>
    public enum EUIInputKind : byte
    {
        /// <summary>无事件。</summary>
        None = 0,

        /// <summary>方向导航。</summary>
        Navigate = 1,

        /// <summary>确认/提交。</summary>
        Submit = 2,

        /// <summary>取消/返回。</summary>
        Cancel = 3,
    }

    /// <summary>
    /// 保存一次输入事件的类别与方向。
    /// </summary>
    public readonly struct UIInputEvent
    {
        /// <summary>获取输入事件类别。</summary>
        public EUIInputKind Kind { get; }

        /// <summary>获取方向导航的方向；非导航事件为 <see cref="UIInputDirection.None"/>。</summary>
        public UIInputDirection Direction { get; }

        /// <summary>
        /// 构造输入事件。
        /// </summary>
        /// <param name="kind">输入事件类别。</param>
        /// <param name="direction">方向导航的方向。</param>
        public UIInputEvent(EUIInputKind kind, UIInputDirection direction)
        {
            Kind = kind;
            Direction = direction;
        }
    }
}
