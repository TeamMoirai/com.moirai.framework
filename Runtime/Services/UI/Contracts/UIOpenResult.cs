namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 以结构化错误码与窗口实例表达开窗结果。
    /// </summary>
    /// <remarks>
    /// 失败结果的 <c>Window</c> 恒为 <c>null</c>，预期失败不通过异常表达。 <br />
    /// R3 收口：窗口引用不再向外公开（业务长期持有窗口引用易绕过 Core 生命周期）， <br />
    /// 外部经 <see cref="TryGetWindow{TWindow}"/> 强类型读取或持 <see cref="WindowHandle"/>。
    /// </remarks>
    public readonly struct UIOpenResult
    {
        /// <summary>获取开窗结果错误码。</summary>
        public EUIErrorCode ErrorCode { get; }

        /// <summary>获取成功时开启的窗口；失败时为 <c>null</c>。</summary>
        internal UIWindow Window { get; }

        /// <summary>获取结果窗口的句柄；失败时为无效句柄。</summary>
        public UIWindowHandle WindowHandle => Window?.Handle ?? default;

        /// <summary>获取开窗是否成功。</summary>
        public bool IsSuccess => ErrorCode == EUIErrorCode.None && Window != null;

        /// <summary>
        /// 尝试以强类型读取开启的窗口；失败或类型不符为假。
        /// </summary>
        /// <typeparam name="TWindow">期望的窗口类型。</typeparam>
        /// <param name="window">读取到的窗口；未命中为 <c>null</c>。</param>
        /// <returns>读取成功为真。</returns>
        public bool TryGetWindow<TWindow>(out TWindow window) where TWindow : UIWindow
        {
            window = Window as TWindow;
            return window != null;
        }

        /// <summary>
        /// 构造开窗结果。
        /// </summary>
        /// <param name="errorCode">开窗结果错误码。</param>
        /// <param name="window">成功时开启的窗口；失败时忽略该参数。</param>
        public UIOpenResult(EUIErrorCode errorCode, UIWindow window)
        {
            ErrorCode = errorCode;
            Window = errorCode == EUIErrorCode.None ? window : null;
        }
    }
}
