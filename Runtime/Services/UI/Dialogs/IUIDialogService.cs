using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 对话框服务契约：Alert/Confirm/Prompt 经统一 ShowAsync 表达，结果恰好完成一次（§11.1）。
    /// </summary>
    /// <remarks>
    /// Dialog 不进页面历史；展示策略 Stack/Queue/Replace 由请求携带。 <br />
    /// 视觉呈现经 <c>IUIDialogPresenter</c> 能力缝（Core 无视觉资源）；服务未注入展示器时 ShowAsync 返回 Unsupported。
    /// </remarks>
    public interface IUIDialogService
    {
        /// <summary>
        /// 展示一个对话框并等待其唯一结果。
        /// </summary>
        /// <param name="request">对话框请求。</param>
        /// <param name="ct">调用方取消令牌；取消以 Caller 来源收尾。</param>
        /// <returns>对话框结果；失败不抛异常。</returns>
        UniTask<UIDialogResult> ShowAsync(UIDialogRequest request, CancellationToken ct = default);

        /// <summary>
        /// 系统返回消费：栈顶/当前对话框可 Back 取消时关闭它并返回真；不可取消或无对话框返回假（Back 交还后续消费者）。
        /// </summary>
        /// <returns>Back 已被对话框消费为真。</returns>
        bool ConsumeBack();
    }
}
