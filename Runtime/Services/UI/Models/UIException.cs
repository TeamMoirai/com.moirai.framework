namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 表示带 UI 错误码的框架异常。
    /// </summary>
    public class UIException : System.Exception
    {
        /// <summary>获取异常对应的 UI 错误码。</summary>
        public EUIErrorCode ErrorCode { get; }

        /// <summary>
        /// 构造带错误码与消息的 UI 异常。
        /// </summary>
        /// <param name="errorCode">异常对应的 UI 错误码。</param>
        /// <param name="message">异常消息。</param>
        public UIException(EUIErrorCode errorCode, string message)
            : base(message)
        {
            ErrorCode = errorCode;
        }
    }
}
