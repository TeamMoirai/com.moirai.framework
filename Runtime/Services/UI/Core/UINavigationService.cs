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
        private readonly List<UIWindow> _history = new List<UIWindow>(16);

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

        /// <summary>获取累计回滚关窗失败数（诊断暴露，不改变对外返回值语义）。</summary>
        public int RollbackFailureCount { get; private set; }

        /// <summary>清空页面历史并使在途导航失效。</summary>
        public void Reset()
        {
            _version++;
            _history.Clear();
        }

        /// <summary>查询指定句柄是否在页面历史中（路由页面判定）。</summary>
        /// <param name="handle">窗口句柄。</param>
        /// <returns>在历史中为真。</returns>
        public bool Contains(UIWindowHandle handle)
        {
            for (var i = 0; i < _history.Count; i++)
            {
                if (_history[i].Handle.Equals(handle))
                {
                    return true;
                }
            }

            return false;
        }

        /// <inheritdoc />
        public async UniTask<UINavigationResult> PushAsync<TWindow, TArgs>(TArgs args, CancellationToken ct = default)
            where TWindow : UIWindow, new()
        {
            if (ct.IsCancellationRequested)
            {
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }

            var version = Begin();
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

            _history.Add(openResult.Window);
            return new UINavigationResult(EUINavigationStatus.Success, openResult.Window);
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

            if (version != _version)
            {
                await RollbackAsync(openResult, ct);
                return new UINavigationResult(EUINavigationStatus.Cancelled, null);
            }

            if (!openResult.IsSuccess)
            {
                return new UINavigationResult(EUINavigationStatus.OpenFailed, null);
            }

            _history.Add(openResult.Window);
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
            if (_history.Count > 0)
            {
                var previous = _history[_history.Count - 1];
                try
                {
                    await _opener.CloseAsync(previous.Handle, ct);
                }
                catch (OperationCanceledException)
                {
                    return new UINavigationResult(EUINavigationStatus.Cancelled, null);
                }

                // 旧页已关闭：无论代次是否失配都必须先从历史移除，避免历史持有已关闭窗口污染状态。
                _history.RemoveAt(_history.Count - 1);
                if (version != _version)
                {
                    return new UINavigationResult(EUINavigationStatus.Cancelled, null);
                }
            }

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

            _history.Add(openResult.Window);
            return new UINavigationResult(EUINavigationStatus.Success, openResult.Window);
        }

        /// <inheritdoc />
        public async UniTask<UINavigationResult> BackAsync(CancellationToken ct = default)
        {
            if (_history.Count == 0)
            {
                return new UINavigationResult(EUINavigationStatus.NotFound, null);
            }

            var version = Begin();
            var top = _history[_history.Count - 1];
            try
            {
                await _opener.CloseAsync(top.Handle, ct);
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
            var previous = _history.Count > 0 ? _history[_history.Count - 1] : null;
            return new UINavigationResult(EUINavigationStatus.Success, previous);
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
                    await _opener.CloseAsync(top.Handle, ct);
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

            _history.Add(openResult.Window);
            return new UINavigationResult(EUINavigationStatus.Success, openResult.Window);
        }

        /// <summary>开启一次导航操作并递增代次。</summary>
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
                _diagnostics?.OnWindowHookFailed();
            }
        }
    }
}
