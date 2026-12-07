using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Dialogs
{
    /// <summary>
    /// 对话框服务：策略排队（Stack/Queue/Replace）、展示驱动与结果恰好一次。
    /// </summary>
    /// <remarks>
    /// Stack：全部立即上屏（展示器自行分层），Back 后进先出只关栈顶；Queue：串行展示，前一个完成后下一个才上屏； <br />
    /// Replace：替换当前，旧结果以替换取消收尾。Back/Replace/Shutdown 由服务发起取消并先落结果， <br />
    /// 展示器续体回来时经完成标记幂等退出——三路（按钮/Back/Shutdown）竞争同一完成源恰好一次。 <br />
    /// 未注入展示器时 ShowAsync 返回 Unsupported，不抛异常。
    /// </remarks>
    public sealed class UIDialogService : IUIDialogService
    {
        /// <summary>展示器；空表示无视觉呈现能力。</summary>
        private readonly IUIDialogPresenter _presenter;

        /// <summary>Stack 策略在展示的层序（尾 = 顶）。</summary>
        private readonly List<PendingDialog> _stack = new List<PendingDialog>(4);

        /// <summary>Queue 策略队列（头 = 先到）。</summary>
        private readonly Queue<PendingDialog> _queue = new Queue<PendingDialog>(4);

        /// <summary>当前正在展示的 Queue/Replace 对话框；空表示无。</summary>
        private PendingDialog _current;

        private bool _isShutdown;

        /// <summary>
        /// 构造对话框服务。
        /// </summary>
        /// <param name="presenter">对话框展示器；空表示无视觉呈现能力。</param>
        public UIDialogService(IUIDialogPresenter presenter)
        {
            _presenter = presenter;
        }

        /// <inheritdoc />
        public UniTask<UIDialogResult> ShowAsync(UIDialogRequest request, CancellationToken ct = default)
        {
            if (request == null)
            {
                return UniTask.FromResult(UIDialogResult.Cancelled(EUIDialogCancelSource.Caller,
                    EUIErrorCode.InvalidRequest));
            }

            if (_isShutdown)
            {
                return UniTask.FromResult(UIDialogResult.Cancelled(EUIDialogCancelSource.Shutdown,
                    EUIErrorCode.Shutdown));
            }

            if (_presenter == null)
            {
                return UniTask.FromResult(new UIDialogResult(EUIErrorCode.Unsupported, null, null,
                    EUIDialogCancelSource.None));
            }

            var pending = new PendingDialog(request, ct);
            switch (request.Policy)
            {
                case EUIDialogPolicy.Queue:
                    _queue.Enqueue(pending);
                    ShowNextIfIdle();
                    break;
                case EUIDialogPolicy.Replace:
                    ReplaceCurrent(pending);
                    break;
                default:
                    // Stack：立即上屏，展示器自行分层；Back 后进先出。
                    _stack.Add(pending);
                    DriveAsync(pending).Forget();
                    break;
            }

            return pending.Completion.Task;
        }

        /// <inheritdoc />
        public bool ConsumeBack()
        {
            if (_isShutdown)
            {
                return false;
            }

            if (_stack.Count > 0)
            {
                var top = _stack[_stack.Count - 1];
                if (!top.Request.AllowBackCancel)
                {
                    return false;
                }

                Complete(top, UIDialogResult.Cancelled(EUIDialogCancelSource.Back));
                return true;
            }

            if (_current != null)
            {
                if (!_current.Request.AllowBackCancel)
                {
                    return false;
                }

                Complete(_current, UIDialogResult.Cancelled(EUIDialogCancelSource.Back));
                return true;
            }

            return false;
        }

        /// <summary>
        /// 关停兜底：全部在途结果以 Shutdown 收尾并清空排队。
        /// </summary>
        internal void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;
            var shutdownResult = UIDialogResult.Cancelled(EUIDialogCancelSource.Shutdown, EUIErrorCode.Shutdown);
            Complete(_current, shutdownResult);
            for (var i = 0; i < _stack.Count; i++)
            {
                Complete(_stack[i], shutdownResult);
            }

            _stack.Clear();
            while (_queue.Count > 0)
            {
                Complete(_queue.Dequeue(), shutdownResult);
            }
        }

        /// <summary>
        /// Queue 空闲则展示队头。
        /// </summary>
        private void ShowNextIfIdle()
        {
            if (_current != null || _isShutdown || _presenter == null || _queue.Count == 0)
            {
                return;
            }

            _current = _queue.Dequeue();
            DriveAsync(_current).Forget();
        }

        /// <summary>
        /// 替换式：旧当前结果以替换取消收尾，新请求直接上屏。
        /// </summary>
        /// <param name="pending">新对话框。</param>
        private void ReplaceCurrent(PendingDialog pending)
        {
            if (_current != null)
            {
                Complete(_current, UIDialogResult.Cancelled(EUIDialogCancelSource.Replaced));
            }

            _current = pending;
            DriveAsync(pending).Forget();
        }

        /// <summary>
        /// 展示驱动：等待展示器产物并结算；服务侧先完成时续体幂等退出。
        /// </summary>
        /// <param name="pending">在途对话框。</param>
        private async UniTaskVoid DriveAsync(PendingDialog pending)
        {
            pending.MarkPresentationStarted();
            UIDialogOutcome outcome;
            try
            {
                outcome = await _presenter.PresentAsync(pending.Request, pending.LinkedToken);
            }
            catch (OperationCanceledException)
            {
                // 服务侧取消（Back/Replace/Shutdown）：结果已落，续体直接退出。
                pending.OnPresentationExited();
                return;
            }
            catch (Exception)
            {
                Complete(pending, new UIDialogResult(EUIErrorCode.LoadFailed, null, null,
                    EUIDialogCancelSource.None));
                pending.OnPresentationExited();
                return;
            }

            pending.OnPresentationExited();
            if (outcome.Source != EUIDialogCancelSource.None)
            {
                Complete(pending, UIDialogResult.Cancelled(outcome.Source));
                return;
            }

            Complete(pending, UIDialogResult.Button(outcome.ButtonId, outcome.InputText));
        }

        /// <summary>
        /// 结算一个在途对话框：恰好一次落结果、收起展示器并推进队列。
        /// </summary>
        /// <param name="pending">在途对话框。</param>
        /// <param name="result">最终结果。</param>
        private void Complete(PendingDialog pending, UIDialogResult result)
        {
            if (pending == null || !pending.TryComplete(result))
            {
                return;
            }

            pending.CancelPresentation();
            _stack.Remove(pending);
            if (ReferenceEquals(_current, pending))
            {
                _current = null;
                ShowNextIfIdle();
            }
        }

        /// <summary>
        /// 在途对话框：完成源、调用方取消登记与服务侧取消令牌成对。
        /// </summary>
        private sealed class PendingDialog
        {
            /// <summary>获取对话框请求。</summary>
            public UIDialogRequest Request { get; }

            /// <summary>获取完成源（恰好一次）。</summary>
            public UniTaskCompletionSource<UIDialogResult> Completion { get; } =
                new UniTaskCompletionSource<UIDialogResult>();

            /// <summary>获取服务侧取消令牌（Back/Replace/Shutdown 触发展示器收起）。</summary>
            public CancellationToken LinkedToken { get; }

            private readonly CancellationTokenSource _linkedSource = new CancellationTokenSource();
            private CancellationTokenRegistration _callerRegistration;
            private int _completed;
            private bool _presentationStarted;
            private bool _presentationExited;
            private bool _cancelIssued;

            /// <summary>
            /// 构造在途对话框。
            /// </summary>
            /// <param name="request">对话框请求。</param>
            /// <param name="ct">调用方取消令牌。</param>
            public PendingDialog(UIDialogRequest request, CancellationToken ct)
            {
                Request = request;
                LinkedToken = _linkedSource.Token;
                if (ct.CanBeCanceled)
                {
                    _callerRegistration = ct.Register(static state =>
                    {
                        var self = (PendingDialog)state;
                        self.TryComplete(UIDialogResult.Cancelled(EUIDialogCancelSource.Caller));
                        self._linkedSource.Cancel();
                    }, this);
                }
            }

            /// <summary>
            /// 结算结果；恰好一次。
            /// </summary>
            /// <param name="result">最终结果。</param>
            /// <returns>本次调用完成结算为真；已被先行路径结算为假。</returns>
            public bool TryComplete(UIDialogResult result)
            {
                if (Interlocked.Exchange(ref _completed, 1) != 0)
                {
                    return false;
                }

                _callerRegistration.Dispose();
                Completion.TrySetResult(result);
                return true;
            }

            /// <summary>
            /// 标记展示驱动已启动（DriveAsync 同步入口调用）。
            /// </summary>
            public void MarkPresentationStarted()
            {
                _presentationStarted = true;
            }

            /// <summary>
            /// 触发服务侧取消令牌（Back/Replace/Shutdown 收起展示器）。
            /// </summary>
            public void CancelPresentation()
            {
                _linkedSource.Cancel();
                _cancelIssued = true;
                // 排队中未启动展示的条目不会被续体标记退出，此处一并收口。
                if (!_presentationStarted)
                {
                    _presentationExited = true;
                }

                TryDisposeSource();
            }

            /// <summary>
            /// 展示器续体已退出（正常/取消/异常三路）：与服务侧取消共同决定释放时机。
            /// </summary>
            public void OnPresentationExited()
            {
                _presentationExited = true;
                TryDisposeSource();
            }

            /// <summary>
            /// 取消已发出且续体已退出时释放取消源；主线程契约下无需互锁。
            /// </summary>
            private void TryDisposeSource()
            {
                if (!_cancelIssued || !_presentationExited)
                {
                    return;
                }

                _linkedSource.Dispose();
            }
        }
    }
}
