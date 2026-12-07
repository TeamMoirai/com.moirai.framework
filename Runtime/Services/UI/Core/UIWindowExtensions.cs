using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 窗口自助操作扩展：UniTask 签名住 Core（Contracts 不依赖 UniTask，§6.2 一行式 API）。
    /// </summary>
    public static class UIWindowExtensions
    {
        /// <summary>
        /// 一行式自助关窗：经所属 UI 服务按句柄异步关闭；未开窗（无上下文）为空操作。
        /// </summary>
        /// <param name="window">目标窗口。</param>
        /// <param name="options">关窗选项。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>关窗任务。</returns>
        public static UniTask CloseSelfAsync(this UIWindow window, UICloseOptions options = default,
            CancellationToken ct = default)
        {
            var ui = window?.Context?.UI;
            return ui != null ? ui.CloseAsync(window.Handle, options, ct) : UniTask.CompletedTask;
        }
    }
}
