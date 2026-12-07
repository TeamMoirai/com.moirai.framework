namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 统一焦点目标契约：跨后端控件实现，Core 只依赖此契约，不持有具体控件类型。
    /// </summary>
    public interface IUIFocusTarget
    {
        /// <summary>获取焦点目标所属窗口句柄。</summary>
        UIWindowHandle OwnerHandle { get; }

        /// <summary>获取当前是否可获得焦点。</summary>
        bool IsFocusable { get; }

        /// <summary>
        /// 获得焦点回调。
        /// </summary>
        void OnFocus();

        /// <summary>
        /// 失焦回调。
        /// </summary>
        void OnBlur();

        /// <summary>
        /// 按方向询问下一个焦点目标。
        /// </summary>
        /// <param name="direction">导航方向。</param>
        /// <returns>方向上的邻位目标；无邻位时为 <c>null</c>。</returns>
        IUIFocusTarget GetNext(UIInputDirection direction);

        /// <summary>
        /// 处理一次输入事件。
        /// </summary>
        /// <param name="input">输入事件。</param>
        void HandleInput(UIInputEvent input);
    }
}
