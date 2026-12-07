using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 对话框展示产物：按钮 Id / 取消来源 / 输入文本。
    /// </summary>
    public readonly struct UIDialogOutcome
    {
        /// <summary>获取点按的按钮 Id；取消为 null。</summary>
        public string ButtonId { get; }

        /// <summary>获取输入文本；非 Prompt 为 null。</summary>
        public string InputText { get; }

        /// <summary>获取取消来源。</summary>
        public EUIDialogCancelSource Source { get; }

        /// <summary>
        /// 构造展示产物。
        /// </summary>
        /// <param name="buttonId">按钮 Id。</param>
        /// <param name="inputText">输入文本。</param>
        /// <param name="source">取消来源。</param>
        public UIDialogOutcome(string buttonId, string inputText, EUIDialogCancelSource source)
        {
            ButtonId = buttonId;
            InputText = inputText;
            Source = source;
        }

        /// <summary>
        /// 按钮产物。
        /// </summary>
        /// <param name="buttonId">按钮 Id。</param>
        /// <param name="inputText">输入文本。</param>
        /// <returns>按钮产物。</returns>
        public static UIDialogOutcome Button(string buttonId, string inputText = null)
        {
            return new UIDialogOutcome(buttonId, inputText, EUIDialogCancelSource.None);
        }

        /// <summary>
        /// 取消产物。
        /// </summary>
        /// <param name="source">取消来源。</param>
        /// <returns>取消产物。</returns>
        public static UIDialogOutcome Cancelled(EUIDialogCancelSource source)
        {
            return new UIDialogOutcome(null, null, source);
        }
    }

    /// <summary>
    /// 对话框展示器能力缝：视觉呈现由应用/Samples 提供，Core 无视觉资源。
    /// </summary>
    /// <remarks>
    /// 实现须在 <paramref name="ct"/> 取消时收起视觉并以取消产物收尾；展示顺序与排队由对话框服务裁决。
    /// </remarks>
    public interface IUIDialogPresenter
    {
        /// <summary>
        /// 展示一个对话框并等待用户输入或取消。
        /// </summary>
        /// <param name="request">对话框请求。</param>
        /// <param name="ct">服务侧取消令牌：Back/Replace/Shutdown 时触发。</param>
        /// <returns>展示产物。</returns>
        UniTask<UIDialogOutcome> PresentAsync(UIDialogRequest request, CancellationToken ct);
    }
}
