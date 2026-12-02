namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 以结构化错误码与窗口实例表达开窗结果。
    /// </summary>
    /// <remarks>
    /// 失败结果的 <see cref="Window"/> 恒为 <c>null</c>，预期失败不通过异常表达。
    /// </remarks>
    public readonly struct UIOpenResult
    {
        /// <summary>获取开窗结果错误码。</summary>
        public EUIErrorCode ErrorCode { get; }

        /// <summary>获取成功时开启的窗口；失败时为 <c>null</c>。</summary>
        public UIWindow Window { get; }

        /// <summary>获取结果窗口的句柄；失败时为无效句柄。</summary>
        public UIWindowHandle WindowHandle => Window?.Handle ?? default;

        /// <summary>获取开窗是否成功。</summary>
        public bool IsSuccess => ErrorCode == EUIErrorCode.None && Window != null;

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
