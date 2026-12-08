namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 以结构化错误码表达宿主初始化结果。
    /// </summary>
    public readonly struct UIHostInitializeResult
    {
        /// <summary>获取宿主初始化结果错误码。</summary>
        public EUIErrorCode ErrorCode { get; }

        /// <summary>获取宿主是否初始化成功。</summary>
        public bool IsSuccess => ErrorCode == EUIErrorCode.None;

        /// <summary>
        /// 构造宿主初始化结果。
        /// </summary>
        /// <param name="errorCode">宿主初始化结果错误码。</param>
        public UIHostInitializeResult(EUIErrorCode errorCode)
        {
            ErrorCode = errorCode;
        }
    }
}
