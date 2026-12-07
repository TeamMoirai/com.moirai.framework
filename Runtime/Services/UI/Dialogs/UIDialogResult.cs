namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 以按钮 Id / 取消来源 / 输入文本表达对话框结果。
    /// </summary>
    /// <remarks>
    /// 任意关闭路径（按钮 / Back / Shutdown / 调用方取消）恰好完成一次结果； <br />
    /// IsCancelled 为真时 <see cref="ButtonId"/> 为空。
    /// </remarks>
    public readonly struct UIDialogResult
    {
        /// <summary>获取结果错误码；None 表示正常收尾（含取消来源）。</summary>
        public EUIErrorCode ErrorCode { get; }

        /// <summary>获取点按的按钮 Id；取消时为空。</summary>
        public string ButtonId { get; }

        /// <summary>获取 Prompt 输入文本；非输入对话框为空。</summary>
        public string InputText { get; }

        /// <summary>获取取消来源；None 表示按钮路径。</summary>
        public EUIDialogCancelSource CancelSource { get; }

        /// <summary>获取是否为取消收尾（按钮路径为假）。</summary>
        public bool IsCancelled => CancelSource != EUIDialogCancelSource.None;

        /// <summary>
        /// 构造对话框结果。
        /// </summary>
        /// <param name="errorCode">结果错误码。</param>
        /// <param name="buttonId">按钮 Id。</param>
        /// <param name="inputText">输入文本。</param>
        /// <param name="cancelSource">取消来源。</param>
        public UIDialogResult(EUIErrorCode errorCode, string buttonId, string inputText,
            EUIDialogCancelSource cancelSource)
        {
            ErrorCode = errorCode;
            ButtonId = buttonId;
            InputText = inputText;
            CancelSource = cancelSource;
        }

        /// <summary>
        /// 按钮路径结果。
        /// </summary>
        /// <param name="buttonId">按钮 Id。</param>
        /// <param name="inputText">输入文本。</param>
        /// <returns>按钮结果。</returns>
        public static UIDialogResult Button(string buttonId, string inputText = null)
        {
            return new UIDialogResult(EUIErrorCode.None, buttonId, inputText, EUIDialogCancelSource.None);
        }

        /// <summary>
        /// 取消路径结果。
        /// </summary>
        /// <param name="source">取消来源。</param>
        /// <param name="errorCode">结果错误码；正常取消为 None。</param>
        /// <returns>取消结果。</returns>
        public static UIDialogResult Cancelled(EUIDialogCancelSource source,
            EUIErrorCode errorCode = EUIErrorCode.None)
        {
            return new UIDialogResult(errorCode, null, null, source);
        }
    }
}
