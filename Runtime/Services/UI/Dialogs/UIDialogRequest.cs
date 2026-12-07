using System;
using System.Collections.Generic;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 对话框展示策略。
    /// </summary>
    public enum EUIDialogPolicy : byte
    {
        /// <summary>栈式：后到者在顶，Back 只关栈顶，其余保持排队。</summary>
        Stack = 0,

        /// <summary>队列式：先到先展示，前一个完成后下一个才展示。</summary>
        Queue = 1,

        /// <summary>替换式：新对话框替换当前，旧结果以替换取消收尾。</summary>
        Replace = 2,
    }

    /// <summary>
    /// 对话框结果取消来源。
    /// </summary>
    public enum EUIDialogCancelSource : byte
    {
        /// <summary>非取消（按钮路径）。</summary>
        None = 0,

        /// <summary>用户点按按钮以外的系统返回取消。</summary>
        Back = 1,

        /// <summary>被新对话框替换。</summary>
        Replaced = 2,

        /// <summary>服务关停兜底。</summary>
        Shutdown = 3,

        /// <summary>调用方取消令牌触发。</summary>
        Caller = 4,
    }

    /// <summary>
    /// 对话框请求：标题/正文（已本地化文本）、按钮 Id 列表、策略与 Back 取消档。
    /// </summary>
    /// <remarks>
    /// 本地化 key/已本地化文本双通道由调用方在构造前解析（Core 不做本地化查询）。
    /// </remarks>
    public sealed class UIDialogRequest
    {
        /// <summary>获取对话框标题（已本地化）。</summary>
        public string Title { get; }

        /// <summary>获取对话框正文（已本地化）。</summary>
        public string Message { get; }

        /// <summary>获取按钮 Id 列表（展示顺序）；空表示展示层自定默认按钮。</summary>
        public IReadOnlyList<string> Buttons { get; }

        /// <summary>获取展示策略。</summary>
        public EUIDialogPolicy Policy { get; }

        /// <summary>获取是否允许系统返回取消；假时 Back 不消费本对话框。</summary>
        public bool AllowBackCancel { get; }

        /// <summary>获取 Prompt 输入校验器；空表示不校验（返回真为通过）。</summary>
        public Func<string, bool> InputValidator { get; }

        /// <summary>
        /// 构造对话框请求。
        /// </summary>
        /// <param name="title">标题（已本地化）。</param>
        /// <param name="message">正文（已本地化）。</param>
        /// <param name="buttons">按钮 Id 列表；空表示展示层自定。</param>
        /// <param name="policy">展示策略；缺省栈式。</param>
        /// <param name="allowBackCancel">是否允许系统返回取消。</param>
        /// <param name="inputValidator">Prompt 输入校验器；空不校验。</param>
        public UIDialogRequest(string title, string message, IReadOnlyList<string> buttons = null,
            EUIDialogPolicy policy = EUIDialogPolicy.Stack, bool allowBackCancel = true,
            Func<string, bool> inputValidator = null)
        {
            Title = title;
            Message = message;
            Buttons = buttons ?? Array.Empty<string>();
            Policy = policy;
            AllowBackCancel = allowBackCancel;
            InputValidator = inputValidator;
        }
    }
}
