using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 关窗协调器：状态迁移 → 视图清理 → 过渡 → 出栈 → 销毁/停放 → 诊断。
    /// </summary>
    /// <remarks>
    /// 窗口覆写 <see cref="UIWindow.Transition"/> 时走关窗过渡：过渡期间锁交互，播完再停放/销毁； <br />
    /// 过渡为 fire-and-forget 续体（对齐旧版 InternalCloseAsync 的 Forget 语义），同步关窗路径不受影响； <br />
    /// 被重开/销毁接管时旧续体经代次快照失配自动退出，不再拆锁或隐藏刚重开的窗口。 <br />
    /// 停放档（CacheTimeToDestroy）的延时销毁随停放计时接入；当前统一立即销毁视图。
    /// </remarks>
    public sealed class UICloseCoordinator
    {
        /// <summary>共享窗口栈。</summary>
        private readonly UIWindowLedger _ledger;

        /// <summary>UI 诊断。</summary>
        private readonly UIDiagnostics _diagnostics;

        /// <summary>关窗终止回调（含过渡续体路径）：停放/销毁出栈后刷新焦点与模态压制位。</summary>
        private readonly Action<UIWindowHandle> _onFinalized;

        /// <summary>
        /// 构造关窗协调器。
        /// </summary>
        /// <param name="ledger">共享窗口栈。</param>
        /// <param name="diagnostics">UI 诊断。</param>
        /// <param name="onFinalized">关窗终止回调；过渡续体异步出栈后刷新压制位用，可为空。</param>
        public UICloseCoordinator(UIWindowLedger ledger, UIDiagnostics diagnostics,
            Action<UIWindowHandle> onFinalized = null)
        {
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
            _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            _onFinalized = onFinalized;
        }

        /// <summary>
        /// 关闭一个窗口；句柄未命中时静默返回。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="options">关窗选项。</param>
        /// <param name="ct">取消令牌。</param>
        public UniTask CloseAsync(UIWindowHandle handle, UICloseOptions options, CancellationToken ct)
        {
            if (!_ledger.TryGetByHandle(handle, out var window))
            {
                return UniTask.CompletedTask;
            }

            // 作废在途开窗/过渡轮次：本轮接管后，旧续体回来时经 IsCurrent 判定自动退出。
            window.EpochGuard.Invalidate();

            try
            {
                (window as IUIWindowLifecycle)?.OnClosing();
            }
            catch (Exception)
            {
                _diagnostics.OnWindowHookFailed();
            }

            window.Runtime.TransitionTo(EUIWindowState.Closing);
            window.ReleaseBindingScope();

            var transition = (window as IUITransitionProvider)?.Transition;
            if (transition != null)
            {
                // 过渡档：锁交互后由续体播完再终止；主路径立即返回（同步关窗契约不受影响）。
                LockInteraction(window);
                var epoch = window.EpochGuard.BeginTransition();
                CloseWithTransitionAsync(window, transition, epoch).Forget();
                return UniTask.CompletedTask;
            }

            FinalizeClose(window);
            return UniTask.CompletedTask;
        }

        /// <summary>关窗过渡续体：播完（或异常退 Snap 终态）再走终止路径；代次失配即退出。</summary>
        /// <param name="window">关闭中的窗口。</param>
        /// <param name="transition">窗口过渡。</param>
        /// <param name="epoch">本轮过渡代次快照。</param>
        private async UniTaskVoid CloseWithTransitionAsync(UIWindow window, IUITransition transition,
            UITransitionEpoch epoch)
        {
            try
            {
                await transition.Play(false, CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception)
            {
                _diagnostics.OnWindowHookFailed();
                try
                {
                    transition.Snap(false);
                }
                catch (Exception)
                {
                    _diagnostics.OnWindowHookFailed();
                }
            }

            // 被重开/销毁接管：本轮特权失效，锁与终止由接管方处理。
            if (!window.EpochGuard.IsCurrent(epoch))
            {
                return;
            }

            UnlockInteraction(window);
            FinalizeClose(window);
        }

        /// <summary>终止路径：停放档交还视图，其余销毁视图与窗口实例；终止后回调服务刷新焦点与压制位。</summary>
        /// <param name="window">终止中的窗口。</param>
        private void FinalizeClose(UIWindow window)
        {
            // 永久停放档（CacheTimeToDestroy < 0）：视图停放、窗口保留实例，重开走 0GC 复用路径；
            // 其余档位销毁视图与窗口实例（延时销毁随停放计时接入）。
            if (UIWindowRegistry.TryGetDescriptor(window.GetType(), out var descriptor)
                && descriptor.CacheTimeToDestroy < 0f)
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
                    _diagnostics.OnWindowHookFailed();
                }

                _onFinalized?.Invoke(window.Handle);
                _diagnostics.OnWindowClosed();
                return;
            }

            window.View?.SetVisible(false);
            window.View?.Destroy();
            window.SetView(null);
            _ledger.Pop(window.Handle);
            window.Runtime.TransitionTo(EUIWindowState.Destroyed);
            try
            {
                (window as IUIWindowLifecycle)?.OnDestroyed();
            }
            catch (Exception)
            {
                _diagnostics.OnWindowHookFailed();
            }

            _onFinalized?.Invoke(window.Handle);
            _diagnostics.OnWindowClosed();
        }

        /// <summary>过渡期间锁交互：状态位与视图同步下压（模态压制位由服务随租约仲裁维持）。</summary>
        /// <param name="window">目标窗口。</param>
        private static void LockInteraction(UIWindow window)
        {
            window.Runtime.Interactable = false;
            window.View?.SetInteractable(false);
        }

        /// <summary>过渡结束交还交互。</summary>
        /// <param name="window">目标窗口。</param>
        private static void UnlockInteraction(UIWindow window)
        {
            window.Runtime.Interactable = true;
            window.View?.SetInteractable(true);
        }
    }
}
