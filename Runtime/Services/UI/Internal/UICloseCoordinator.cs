using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 关窗协调器：状态迁移 → 视图清理 → 过渡 → 出栈 → 销毁/停放 → 诊断；关窗任务在终止时结算。
    /// </summary>
    /// <remarks>
    /// 窗口覆写 <see cref="UIWindow.Transition"/> 时走关窗过渡：过渡期间锁交互，播完再停放/销毁； <br />
    /// 关窗任务共享同一条目完成源：重复关闭/等待关闭都拿到同一终止时点，生命周期钩子不重入； <br />
    /// 装载中关窗先登记关闭请求再取消共享装载，由开窗续体在装载安全点回滚并完成本任务。
    /// </remarks>
    public sealed class UICloseCoordinator
    {
        /// <summary>共享窗口栈。</summary>
        private readonly UIWindowLedger _ledger;

        /// <summary>UI 诊断。</summary>
        private readonly UIDiagnostics _diagnostics;

        /// <summary>关窗终止回调（含过渡续体路径）：停放/销毁出栈后刷新焦点与模态压制位。</summary>
        private readonly Action<UIWindowHandle> _onFinalized;

        /// <summary>转场超时调度；空表示不限时。</summary>
        private readonly UITransitionTimeoutScheduler _transitionTimeout;

        /// <summary>
        /// 构造关窗协调器。
        /// </summary>
        /// <param name="ledger">共享窗口栈。</param>
        /// <param name="diagnostics">UI 诊断。</param>
        /// <param name="onFinalized">关窗终止回调；停放/销毁出栈后刷新压制位用，可为空。</param>
        /// <param name="transitionTimeout">转场超时调度；空表示不限时。</param>
        public UICloseCoordinator(UIWindowLedger ledger, UIDiagnostics diagnostics,
            Action<UIWindowHandle> onFinalized = null, UITransitionTimeoutScheduler transitionTimeout = null)
        {
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
            _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            _onFinalized = onFinalized;
            _transitionTimeout = transitionTimeout;
        }

        /// <summary>
        /// 关闭一个窗口；任务在窗口终止（停放或销毁）时结算，句柄未命中时静默完成。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="options">关窗选项。</param>
        /// <param name="ct">取消令牌：仅取消提交前的等待；关闭提交后外部取消不撤销清理。</param>
        public UniTask CloseAsync(UIWindowHandle handle, UICloseOptions options, CancellationToken ct)
        {
            if (!_ledger.TryGetEntryByHandle(handle, out var entry))
            {
                return UniTask.CompletedTask;
            }

            var window = entry.Window;

            // 装载中：不非法跳 Closing；先登记关闭请求再取消共享装载，保证取消引发的同步续体看到 CloseRequested。
            if (window.Runtime.State == EUIWindowState.Loading)
            {
                var pendingClose = entry.RequestClose();
                entry.CancelOpenLoad();
                return pendingClose.Task;
            }

            // 已提交关闭：重复关闭共享同一完成任务，生命周期钩子不重入。
            if (entry.IsClosing)
            {
                return entry.CloseCompletion != null ? entry.CloseCompletion.Task : UniTask.CompletedTask;
            }

            var transition = (window as IUITransitionProvider)?.Transition;
            var completion = transition != null
                ? entry.RequestClose()
                : BeginSynchronousClose(entry);

            // 作废在途开窗/过渡轮次：本轮接管后，旧续体回来时经 IsCurrent 判定自动退出。
            window.EpochGuard.Invalidate();

            try
            {
                (window as IUIWindowLifecycle)?.OnClosing();
            }
            catch (Exception)
            {
                _diagnostics.OnWindowHookFailed(window.WindowId);
            }

            window.Runtime.TransitionTo(EUIWindowState.Closing);
            window.ReleaseBindingScope();

            if (transition != null)
            {
                // 过渡档：锁交互后由续体播完再终止；主任务随条目完成源结算。
                LockInteraction(window);
                var epoch = window.EpochGuard.BeginTransition();
                CloseWithTransitionAsync(window, transition, epoch, entry).Forget();
                return completion.Task;
            }

            FinalizeClose(window, entry);
            return completion != null ? completion.Task : UniTask.CompletedTask;
        }

        /// <summary>同步关窗路径：标记关闭但不分配完成源（无异步等待者）。</summary>
        private static UniTaskCompletionSource BeginSynchronousClose(UIWindowEntry entry)
        {
            entry.BeginClose();
            return null;
        }

        /// <summary>
        /// 关窗过渡续体：播完（或异常退 Snap 终态）再走终止路径并结算完成源。
        /// </summary>
        /// <param name="window">关闭中的窗口。</param>
        /// <param name="transition">窗口过渡。</param>
        /// <param name="epoch">本轮过渡代次快照。</param>
        /// <param name="entry">窗口条目（结算关窗完成源）。</param>
        private async UniTaskVoid CloseWithTransitionAsync(UIWindow window, IUITransition transition,
            UITransitionEpoch epoch, UIWindowEntry entry)
        {
            // 关窗过渡：超时/异常退 Snap 终态，不悬挂等待者。
            var snapRequired = false;
            try
            {
                if (_transitionTimeout != null && _transitionTimeout.TimeoutSeconds > 0f)
                {
                    var timeout = _transitionTimeout.Begin();
                    int winner;
                    try
                    {
                        winner = await UniTask.WhenAny(transition.Play(false, CancellationToken.None),
                            timeout.Completion.Task);
                    }
                    finally
                    {
                        timeout.End();
                    }

                    if (winner == 1)
                    {
                        _diagnostics.OnTransitionTimeout(window.WindowId);
                        snapRequired = true;
                    }
                }
                else
                {
                    await transition.Play(false, CancellationToken.None);
                }
            }
            catch (Exception)
            {
                _diagnostics.OnWindowHookFailed(window.WindowId);
                snapRequired = true;
            }

            if (snapRequired)
            {
                try
                {
                    transition.Snap(false);
                }
                catch (Exception)
                {
                    _diagnostics.OnWindowHookFailed(window.WindowId);
                }
            }

            UnlockInteraction(window);
            FinalizeClose(window, entry);
        }

        /// <summary>
        /// 关停路径：对账本中全部 Record（含停放）强制终止——跳过关窗过渡，不等待异步续体。
        /// </summary>
        public void ShutdownAll()
        {
            var windows = _ledger.GetAllWindows();
            for (var i = 0; i < windows.Count; i++)
            {
                ForceFinalize(windows[i]);
            }
        }

        /// <summary>
        /// 关停强制终止单个窗口：停放销毁、其余跳过过渡直接终止；已终态跳过。
        /// </summary>
        /// <param name="window">目标窗口。</param>
        private void ForceFinalize(UIWindow window)
        {
            var state = window.Runtime.State;
            if (state is EUIWindowState.Destroyed or EUIWindowState.Failed or EUIWindowState.Cancelled)
            {
                return;
            }

            if (state == EUIWindowState.Parked)
            {
                DestroyParked(window);
                return;
            }

            if (!_ledger.TryGetEntryByHandle(window.Handle, out var entry))
            {
                DestroyParked(window);
                return;
            }

            if (state == EUIWindowState.Loading)
            {
                // 装载中：视图未挂接，不补 OnClosing、不落 Closing（非法迁移），直接销毁。
                ForceDestroy(window, entry);
                return;
            }

            if (entry.IsClosing)
            {
                // Closing 中途（转场未完）：跳过等待直接终止。
                FinalizeClose(window, entry);
                return;
            }

            try
            {
                (window as IUIWindowLifecycle)?.OnClosing();
            }
            catch (Exception)
            {
                _diagnostics.OnWindowHookFailed(window.WindowId);
            }

            window.Runtime.TransitionTo(EUIWindowState.Closing);
            window.ReleaseBindingScope();
            entry.BeginClose();
            FinalizeClose(window, entry);
        }

        /// <summary>
        /// 销毁停放档（缓存到期/Trim/低内存/关停）：移出停放表、销毁视图与实例并落终态。
        /// </summary>
        /// <param name="window">停放中的窗口。</param>
        internal void DestroyParked(UIWindow window)
        {
            window.View?.SetVisible(false);
            window.View?.Destroy();
            window.SetView(null);
            window.CancelLifetime();
            _ledger.TakeParked(window.WindowId);
            window.Runtime.TransitionTo(EUIWindowState.Destroyed);
            try
            {
                (window as IUIWindowLifecycle)?.OnDestroyed();
            }
            catch (Exception)
            {
                _diagnostics.OnWindowHookFailed(window.WindowId);
            }

            (window as IUIWindowActivation)?.OnWindowDisposed();
            _onFinalized?.Invoke(window.Handle);
            _diagnostics.OnWindowClosed(window.WindowId);
        }

        /// <summary>
        /// 装载中窗口的强制销毁：出栈、销毁视图并直接落 Destroyed。
        /// </summary>
        /// <param name="window">目标窗口。</param>
        /// <param name="entry">窗口条目。</param>
        private void ForceDestroy(UIWindow window, UIWindowEntry entry)
        {
            window.ReleaseBindingScope();
            window.View?.Destroy();
            window.SetView(null);
            window.CancelLifetime();
            _ledger.Pop(window.Handle);
            window.Runtime.TransitionTo(EUIWindowState.Destroyed);
            try
            {
                (window as IUIWindowLifecycle)?.OnDestroyed();
            }
            catch (Exception)
            {
                _diagnostics.OnWindowHookFailed(window.WindowId);
            }

            (window as IUIWindowActivation)?.OnWindowDisposed();
            _onFinalized?.Invoke(window.Handle);
            _diagnostics.OnWindowClosed(window.WindowId);
            entry.CompleteClose();
        }

        /// <summary>
        /// 终止路径：停放档交还视图，其余销毁视图与窗口实例；终止后刷新压制位并结算关窗完成源。
        /// </summary>
        /// <param name="window">终止中的窗口。</param>
        /// <param name="entry">窗口条目。</param>
        private void FinalizeClose(UIWindow window, UIWindowEntry entry)
        {
            // 幂等守卫：关停已强制终止后，迟到的过渡续体不再重复销毁。
            if (!entry.IsClosing)
            {
                return;
            }

            // 缓存档（CacheTimeToDestroy ≠ 0）：视图停放、窗口保留实例，TTL 由服务 Tick 结算，重开走复用路径；
            // 其余档位销毁视图与窗口实例。
            if (UIWindowRegistry.TryGetDescriptor(window.GetType(), out var descriptor)
                && descriptor.CacheTimeToDestroy != 0f)
            {
                window.View?.Park();
                _ledger.Park(window.Handle);
                window.Runtime.TransitionTo(EUIWindowState.Parked);
                try
                {
                    (window as IUIWindowLifecycle)?.OnParked();
                }
                catch (Exception)
                {
                    _diagnostics.OnWindowHookFailed(window.WindowId);
                }

                (window as IUIWindowActivation)?.OnDeactivated();
                _onFinalized?.Invoke(window.Handle);
                _diagnostics.OnWindowClosed(window.WindowId);
                entry.CompleteClose();
                return;
            }

            window.View?.SetVisible(false);
            window.View?.Destroy();
            window.SetView(null);
            window.CancelLifetime();
            _ledger.Pop(window.Handle);
            window.Runtime.TransitionTo(EUIWindowState.Destroyed);
            try
            {
                (window as IUIWindowLifecycle)?.OnDestroyed();
            }
            catch (Exception)
            {
                _diagnostics.OnWindowHookFailed(window.WindowId);
            }

            // Destroy 先 Deactivate（若仍激活）再 Dispose，均由窗口转发 VM。
            (window as IUIWindowActivation)?.OnDeactivated();
            (window as IUIWindowActivation)?.OnWindowDisposed();
            _onFinalized?.Invoke(window.Handle);
            _diagnostics.OnWindowClosed(window.WindowId);
            entry.CompleteClose();
        }

        /// <summary>
        /// 过渡期间锁交互：状态位与视图同步下压（模态压制位由服务随租约仲裁维持）。
        /// </summary>
        /// <param name="window">目标窗口。</param>
        private static void LockInteraction(UIWindow window)
        {
            window.Runtime.Interactable = false;
            window.View?.SetInteractable(false);
        }

        /// <summary>
        /// 过渡结束交还交互。
        /// </summary>
        /// <param name="window">目标窗口。</param>
        private static void UnlockInteraction(UIWindow window)
        {
            window.Runtime.Interactable = true;
            window.View?.SetInteractable(true);
        }
    }
}
