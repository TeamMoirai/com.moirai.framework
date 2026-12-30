using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 页面导航服务：历史只持有已提交的页面窗口；每次导航递增代次，被取代的在途操作返回 Cancelled。
    /// </summary>
    /// <remarks>
    /// 代次约定：Begin 记录版本；开窗完成与提交前各校验一次；版本不一致的在途操作回滚本次开窗并返回 Cancelled，不得改写新状态。<br />
    /// 历史项持有窗口实例，不持有渲染视图。
    /// </remarks>
    public sealed class UINavigationService : IUINavigationService
    {
        /// <summary>导航开窗缝。</summary>
        private readonly IUINavigationOpener _opener;

        /// <summary>可选路由守卫：返回假时拒绝路由导航并返回 GuardRejected。</summary>
        private readonly Func<string, bool> _routeGuard;

        /// <summary>可选诊断槽：回滚关窗失败时计数。</summary>
        private readonly UIDiagnostics _diagnostics;

        /// <summary>页面历史：索引越大越靠栈顶。</summary>
        private readonly List<UIPageHistoryItem> _history = new List<UIPageHistoryItem>(16);

        /// <summary>导航代次版本；Begin 递增。</summary>
        private int _version;

        /// <summary>
        /// 构造页面导航服务。
        /// </summary>
        /// <param name="opener">导航开窗缝。</param>
        /// <param name="routeGuard">可选路由守卫；空表示不守卫。</param>
        /// <param name="diagnostics">可选诊断槽；空表示不记回滚失败。</param>
        public UINavigationService(IUINavigationOpener opener, Func<string, bool> routeGuard = null,
            UIDiagnostics diagnostics = null)
        {
            _opener = opener ?? throw new ArgumentNullException(nameof(opener));
            _routeGuard = routeGuard;
            _diagnostics = diagnostics;
        }

        /// <summary>获取当前页面历史深度。</summary>
        public int Depth => _history.Count;

        /// <summary>获取当前页窗口（历史末项）；无历史或页面已销毁时为 <c>null</c>。</summary>
        public UIWindow CurrentPage
        {
            get
            {
                if (_history.Count == 0)
                {
                    return null;
                }

                var page = _history[_history.Count - 1];
                return page.Window != null && page.Window.Runtime.State != EUIWindowState.Destroyed
                    ? page.Window
                    : null;
            }
        }

        /// <summary>获取累计回滚关窗失败数（诊断暴露，不改变对外返回值语义）。</summary>
        public int RollbackFailureCount { get; private set; }

        /// <summary>
        /// 清空页面历史并使在途导航失效。
        /// </summary>
        public void Reset()
        {
            _version++;
            _history.Clear();
        }

        /// <summary>
        /// 查询指定句柄是否在页面历史中（路由页面判定）。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <returns>在历史中为真。</returns>
        public bool Contains(UIWindowHandle handle)
        {
            for (var i = 0; i < _history.Count; i++)
            {
                if (_history[i].Window.Handle.Equals(handle))
                {
                    return true;
                }
            }

            return false;
        }

        /// <inheritdoc />
        public UniTask<UINavigationResult> PushAsync<TWindow, TArgs>(TArgs args, CancellationToken ct = default)
            where TWindow : UIWindow, new()
        {
            if (ct.IsCancellationRequested)
            {
                return UniTask.FromResult(new UINavigationResult(EUINavigationStatus.Cancelled, null));
            }

            var version = Begin();
            var windowId = typeof(TWindow).Name;
            GameProfiler.BeginSample("UI.Navigate");
            UniTask<UIOpenResult> pending;
            try
            {
                pending = _opener.OpenAsync<TWindow, TArgs>(windowId, args, ct);
            }
            catch (OperationCanceledException)
            {
                GameProfiler.EndSample();
                return UniTask.FromResult(new UINavigationResult(EUINavigationStatus.Cancelled, null));
            }
            catch (Exception ex)
            {
                GameProfiler.EndSample();
                return UniTask.FromException<UINavigationResult>(ex);
            }

            // 同步完成快路径：复用/已开窗不进入 async 状态机（Debug/Release 稳定 0 状态机分配）。
            if (pending.Status == UniTaskStatus.Succeeded)
            {
                GameProfiler.EndSample();
                return FinalizePush<TWindow, TArgs>(version, pending.GetAwaiter().GetResult(), windowId, args, ct);
            }

            return AwaitPushAsync<TWindow, TArgs>(pending, version, windowId, args, ct);
        }

        /// <summary>typed Push 的同步结算：代次校验、失败映射与历史提交。</summary>
        private UniTask<UINavigationResult> FinalizePush<TWindow, TArgs>(int version, UIOpenResult openResult,
            string windowId, TArgs args, CancellationToken ct) where TWindow : UIWindow, new()
        {
            if (version != _version)
            {
                return RollbackThenCancelAsync(openResult, ct);
            }

            if (!openResult.IsSuccess)
            {
                return UniTask.FromResult(new UINavigationResult(EUINavigationStatus.OpenFailed, null));
            }

            AddTypedHistory<TWindow, TArgs>(openResult, windowId, args);
            return UniTask.FromResult(new UINavigationResult(EUINavigationStatus.Success, openResult.Window));
        }

        /// <summary>typed Push 的异步续体：仅真正跨帧开窗进入。</summary>
        private async UniTask<UINavigationResult> AwaitPushAsync<TWindow, TArgs>(UniTask<UIOpenResult> pending,
            int version, string windowId, TArgs args, CancellationToken ct) where TWindow : UIWindow, new()
        {
            UIOpenResult openResult;
            try
            {
                openResult = await pending;
            }
            catch (OperationCanceledException)
            {
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }
            finally
            {
                GameProfiler.EndSample();
            }

            return await FinalizePush<TWindow, TArgs>(version, openResult, windowId, args, ct);
        }

        /// <summary>被取代的在途开窗：先回滚再返回 Cancelled。</summary>
        private async UniTask<UINavigationResult> RollbackThenCancelAsync(UIOpenResult openResult,
            CancellationToken ct)
        {
            await RollbackAsync(openResult, ct);
            return new UINavigationResult(EUINavigationStatus.Cancelled, null);
        }

        /// <inheritdoc />
        public UniTask<UINavigationResult> PushAsync(string routeId, CancellationToken ct = default)
        {
            return PushRouteCoreAsync(routeId, default(UIEmptyArgs), false, ct);
        }

        /// <inheritdoc />
        public UniTask<UINavigationResult> PushAsync<TArgs>(string routeId, TArgs args, CancellationToken ct = default)
            where TArgs : IUIParameterSet
        {
            return PushRouteCoreAsync(routeId, args, true, ct);
        }

        /// <summary>
        /// 路由导航共用主干：守卫 → 代次 → 开窗（typed/无参）→ 提交或回滚。
        /// </summary>
        private async UniTask<UINavigationResult> PushRouteCoreAsync<TArgs>(string routeId, TArgs args,
            bool typed, CancellationToken ct) where TArgs : IUIParameterSet
        {
            if (ct.IsCancellationRequested)
            {
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }

            if (_routeGuard != null && !_routeGuard(routeId))
            {
                return new UINavigationResult(EUINavigationStatus.GuardRejected, null);
            }

            var version = Begin();
            UIOpenResult openResult;
            GameProfiler.BeginSample("UI.Navigate");
            try
            {
                openResult = typed
                    ? await _opener.OpenRouteAsync(routeId, args, ct)
                    : await _opener.OpenRouteAsync(routeId, ct);
            }
            catch (OperationCanceledException)
            {
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }
            finally
            {
                GameProfiler.EndSample();
            }

            if (version != _version)
            {
                await RollbackAsync(openResult, ct);
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }

            if (!openResult.IsSuccess)
            {
                return new UINavigationResult(EUINavigationStatus.OpenFailed, null);
            }

            AddRouteHistory(openResult, routeId, args, typed);
            return new UINavigationResult(EUINavigationStatus.Success, openResult.Window);
        }

        /// <inheritdoc />
        public async UniTask<UINavigationResult> ReplaceAsync<TWindow, TArgs>(TArgs args, CancellationToken ct = default)
            where TWindow : UIWindow, new()
        {
            if (ct.IsCancellationRequested)
            {
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }

            var version = Begin();
            var windowId = typeof(TWindow).Name;

            // 目标页成功并提交后再关旧页：目标失败保留原页与历史。
            UIOpenResult openResult;
            GameProfiler.BeginSample("UI.Navigate");
            try
            {
                openResult = await _opener.OpenAsync<TWindow, TArgs>(windowId, args, ct);
            }
            catch (OperationCanceledException)
            {
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }
            finally
            {
                GameProfiler.EndSample();
            }

            if (version != _version)
            {
                await RollbackAsync(openResult, ct);
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }

            if (!openResult.IsSuccess)
            {
                return new UINavigationResult(EUINavigationStatus.OpenFailed, null);
            }

            if (_history.Count > 0)
            {
                var previous = _history[_history.Count - 1];
                bool closed;
                try
                {
                    closed = await _opener.CloseAsync(previous.Window.Handle, ct);
                }
                catch (OperationCanceledException)
                {
                    closed = false;
                }

                // 无论旧页是否关闭成功都移出历史，避免历史持有被替换页污染状态。
                _history.RemoveAt(_history.Count - 1);
                if (!closed)
                {
                    RollbackFailureCount++;
                    _diagnostics?.OnWindowHookFailed(previous.Window.WindowId);
                }

                if (version != _version)
                {
                    await RollbackAsync(openResult, ct);
                    return new UINavigationResult(EUINavigationStatus.Cancelled, null);
                }
            }

            AddTypedHistory<TWindow, TArgs>(openResult, windowId, args);
            return new UINavigationResult(EUINavigationStatus.Success, openResult.Window);
        }

        /// <inheritdoc />
        public UniTask<UINavigationResult> BackAsync(CancellationToken ct = default)
        {
            if (_history.Count == 0)
            {
                return UniTask.FromResult(new UINavigationResult(EUINavigationStatus.NotFound, null));
            }

            var version = Begin();
            var top = _history[_history.Count - 1];
            GameProfiler.BeginSample("UI.Navigate");
            UniTask<bool> pending;
            try
            {
                pending = _opener.CloseAsync(top.Window.Handle, ct);
            }
            catch (OperationCanceledException)
            {
                GameProfiler.EndSample();
                return UniTask.FromResult(new UINavigationResult(EUINavigationStatus.Cancelled, null));
            }
            catch (Exception ex)
            {
                GameProfiler.EndSample();
                return UniTask.FromException<UINavigationResult>(ex);
            }

            if (pending.Status == UniTaskStatus.Succeeded)
            {
                GameProfiler.EndSample();
                return FinalizeBack(version, ct);
            }

            return AwaitBackAsync(pending, version, ct);
        }

        /// <summary>Back 的同步结算：历史出栈、无前序页时直接完成；有前序页按停放态决定是否异步重开。</summary>
        private UniTask<UINavigationResult> FinalizeBack(int version, CancellationToken ct)
        {
            if (version != _version)
            {
                return UniTask.FromResult(new UINavigationResult(EUINavigationStatus.Cancelled, null));
            }

            _history.RemoveAt(_history.Count - 1);
            var previous = _history.Count > 0 ? _history[_history.Count - 1] : null;
            if (previous != null && previous.NeedsReopen)
            {
                return ReopenPreviousAsync(version, previous, ct);
            }

            return UniTask.FromResult(new UINavigationResult(EUINavigationStatus.Success, previous?.Window));
        }

        /// <summary>Back 的异步续体：仅关窗跨帧进入。</summary>
        private async UniTask<UINavigationResult> AwaitBackAsync(UniTask<bool> pending, int version,
            CancellationToken ct)
        {
            try
            {
                await pending;
            }
            catch (OperationCanceledException)
            {
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }
            finally
            {
                GameProfiler.EndSample();
            }

            return await FinalizeBack(version, ct);
        }

        /// <summary>恢复/重建前序停放或销毁页面：按历史参数重开并结算。</summary>
        private async UniTask<UINavigationResult> ReopenPreviousAsync(int version, UIPageHistoryItem previous,
            CancellationToken ct)
        {
            UIOpenResult reopened;
            try
            {
                reopened = await previous.Reopen(ct);
            }
            catch (OperationCanceledException)
            {
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }

            if (version != _version)
            {
                await RollbackAsync(reopened, ct);
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }

            if (!reopened.IsSuccess)
            {
                return new UINavigationResult(EUINavigationStatus.OpenFailed, null);
            }

            previous.Window = reopened.Window;
            return new UINavigationResult(EUINavigationStatus.Success, previous.Window);
        }

        /// <inheritdoc />
        public async UniTask<UINavigationResult> ResetAsync<TWindow, TArgs>(TArgs args, CancellationToken ct = default)
            where TWindow : UIWindow, new()
        {
            if (ct.IsCancellationRequested)
            {
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }

            var version = Begin();
            while (_history.Count > 0)
            {
                var top = _history[_history.Count - 1];
                try
                {
                    await _opener.CloseAsync(top.Window.Handle, ct);
                }
                catch (OperationCanceledException)
                {
                    return new UINavigationResult(EUINavigationStatus.Cancelled, null);
                }

                if (version != _version)
                {
                    return new UINavigationResult(EUINavigationStatus.Cancelled, null);
                }

                _history.RemoveAt(_history.Count - 1);
            }

            var windowId = typeof(TWindow).Name;
            UIOpenResult openResult;
            try
            {
                openResult = await _opener.OpenAsync<TWindow, TArgs>(windowId, args, ct);
            }
            catch (OperationCanceledException)
            {
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }

            if (version != _version)
            {
                await RollbackAsync(openResult, ct);
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }

            if (!openResult.IsSuccess)
            {
                return new UINavigationResult(EUINavigationStatus.OpenFailed, null);
            }

            AddTypedHistory<TWindow, TArgs>(openResult, windowId, args);
            return new UINavigationResult(EUINavigationStatus.Success, openResult.Window);
        }

        /// <summary>
        /// 开启一次导航操作并递增代次。
        /// </summary>
        /// <returns>本次操作的代次版本。</returns>
        private int Begin()
        {
            _version++;
            return _version;
        }

        /// <summary>
        /// 回滚被取消的在途开窗：关窗失败不再静默吞掉，记入 <see cref="RollbackFailureCount"/> 与诊断槽；
        /// 对外导航结果仍保持 Cancelled 语义不变。
        /// </summary>
        /// <param name="openResult">已完成的在途开窗结果。</param>
        /// <param name="ct">取消令牌。</param>
        private async UniTask RollbackAsync(UIOpenResult openResult, CancellationToken ct)
        {
            if (!openResult.IsSuccess)
            {
                return;
            }

            bool closed;
            try
            {
                closed = await _opener.CloseAsync(openResult.WindowHandle, ct);
            }
            catch (OperationCanceledException)
            {
                closed = false;
            }

            if (!closed)
            {
                RollbackFailureCount++;
                _diagnostics?.OnWindowHookFailed(openResult.Window?.WindowId);
            }
        }

        /// <summary>
        /// 历史入栈：typed 开窗页携带按历史参数重开的回调。
        /// </summary>
        /// <typeparam name="TWindow">页面窗口类型。</typeparam>
        /// <typeparam name="TArgs">页面参数类型。</typeparam>
        /// <param name="openResult">开窗结果。</param>
        /// <param name="windowId">页面标识。</param>
        /// <param name="args">页面参数。</param>
        private void AddTypedHistory<TWindow, TArgs>(UIOpenResult openResult, string windowId, TArgs args)
            where TWindow : UIWindow, new()
        {
            _history.Add(new UIPageHistoryItem(openResult.Window,
                token => _opener.OpenAsync<TWindow, TArgs>(windowId, args, token)));
        }

        /// <summary>
        /// 历史入栈：路由页携带按路由重开的回调。
        /// </summary>
        /// <typeparam name="TArgs">页面参数类型。</typeparam>
        /// <param name="openResult">开窗结果。</param>
        /// <param name="routeId">路由标识。</param>
        /// <param name="args">页面参数。</param>
        /// <param name="typed">是否 typed 路由。</param>
        private void AddRouteHistory<TArgs>(UIOpenResult openResult, string routeId, TArgs args, bool typed)
            where TArgs : IUIParameterSet
        {
            if (typed)
            {
                _history.Add(new UIPageHistoryItem(openResult.Window,
                    token => _opener.OpenRouteAsync(routeId, args, token)));
            }
            else
            {
                _history.Add(new UIPageHistoryItem(openResult.Window,
                    token => _opener.OpenRouteAsync(routeId, token)));
            }
        }

        /// <summary>
        /// 页面历史项：窗口实例与重开回调；目标停放/销毁后按回调恢复重建。
        /// </summary>
        private sealed class UIPageHistoryItem
        {
            /// <summary>当前页面窗口实例。</summary>
            internal UIWindow Window;

            /// <summary>重开回调（捕获页面标识与参数）。</summary>
            internal readonly Func<CancellationToken, UniTask<UIOpenResult>> Reopen;

            /// <summary>
            /// 构造历史项。
            /// </summary>
            /// <param name="window">页面窗口。</param>
            /// <param name="reopen">重开回调。</param>
            internal UIPageHistoryItem(UIWindow window, Func<CancellationToken, UniTask<UIOpenResult>> reopen)
            {
                Window = window;
                Reopen = reopen;
            }

            /// <summary>获取是否需要恢复/重建（停放、销毁或失败终态）。</summary>
            internal bool NeedsReopen => Window == null
                || Window.Runtime.State is EUIWindowState.Parked or EUIWindowState.Destroyed
                    or EUIWindowState.Failed or EUIWindowState.Cancelled;
        }
    }
}
