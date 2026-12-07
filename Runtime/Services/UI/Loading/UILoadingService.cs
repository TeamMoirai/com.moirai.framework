using System;
using System.Collections.Generic;
using System.Threading;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Loading
{
    /// <summary>
    /// Loading 服务：引用计数、最短展示、超时与页面级联。
    /// </summary>
    /// <remarks>
    /// 时间基准唯一取 UI 服务 <c>Tick</c> 注入的 realElapseSeconds（暂停冻结由调用方传 0）； <br />
    /// 收起门：计数归零 <b>且</b> 展示时长满足最短展示（先到者等后者）。 <br />
    /// 展示器未注入时全部为空操作。
    /// </remarks>
    public sealed class UILoadingService : IUILoadingService
    {
        /// <summary>展示器；空表示无视觉呈现能力。</summary>
        private readonly IUILoadingPresenter _presenter;

        /// <summary>最短展示时长（unscaled 秒；0 不限）。</summary>
        private readonly float _minDisplaySeconds;

        /// <summary>在途租约对象。</summary>
        private readonly List<LoadingLease> _leases = new List<LoadingLease>(4);

        private int _nextId;
        private bool _isShutdown;

        /// <summary>是否已展示视觉（引用计数从 0 变正时置位）。</summary>
        private bool _isShowing;

        /// <summary>当前展示已持续时长（unscaled 秒累计）。</summary>
        private float _showElapsed;

        /// <summary>
        /// 构造 Loading 服务。
        /// </summary>
        /// <param name="presenter">Loading 展示器；空表示无视觉呈现能力。</param>
        /// <param name="minDisplaySeconds">最短展示时长（unscaled 秒）；不大于 0 不限。</param>
        public UILoadingService(IUILoadingPresenter presenter, float minDisplaySeconds = 0f)
        {
            _presenter = presenter;
            _minDisplaySeconds = minDisplaySeconds > 0f ? minDisplaySeconds : 0f;
        }

        /// <inheritdoc />
        public int ActiveCount => _leases.Count;

        /// <inheritdoc />
        public bool IsShowing => _isShowing;

        /// <inheritdoc />
        public IUILoadingLease Acquire(UILoadingRequest request)
        {
            if (_isShutdown || request == null)
            {
                return new LoadingLease(null, 0, null, 0f, default, true);
            }

            var id = ++_nextId;
            var lease = new LoadingLease(this, id, request.Owner, request.TimeoutSeconds, request.CancellationToken, false);
            _leases.Add(lease);

            if (!_isShowing && _presenter != null)
            {
                _isShowing = true;
                _showElapsed = 0f;
                _presenter.ShowLoading(new UILoadingVisual(_leases.Count, request.Layer));
            }
            else if (_presenter != null && _isShowing)
            {
                _presenter.ShowLoading(new UILoadingVisual(_leases.Count, request.Layer));
            }

            return lease;
        }

        /// <inheritdoc />
        public void ReleaseOwner(object owner)
        {
            for (var i = _leases.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_leases[i].Owner, owner))
                {
                    Release(_leases[i].LeaseId);
                }
            }
        }

        /// <summary>
        /// 释放一个租约：计数递减，收起门为「计数归零且最短展示满足」。
        /// </summary>
        /// <param name="leaseId">租约编号；0 为作废租约，空操作。</param>
        internal void Release(int leaseId)
        {
            if (leaseId <= 0)
            {
                return;
            }

            for (var i = 0; i < _leases.Count; i++)
            {
                if (_leases[i].LeaseId != leaseId)
                {
                    continue;
                }

                _leases[i].MarkDisposed();
                _leases.RemoveAt(i);
                TryCollapse();
                return;
            }
        }

        /// <summary>
        /// 推进计时：超时自动释放、展示时长累计与收起门结算。
        /// </summary>
        /// <param name="realElapseSeconds">真实秒增量（暂停冻结由调用方传 0）。</param>
        internal void Tick(float realElapseSeconds)
        {
            if (_isShowing)
            {
                _showElapsed += realElapseSeconds;
            }

            for (var i = _leases.Count - 1; i >= 0; i--)
            {
                var timeout = _leases[i].TimeoutRemaining;
                if (timeout <= 0f)
                {
                    continue;
                }

                timeout -= realElapseSeconds;
                _leases[i].SetTimeout(timeout);
                if (timeout <= 0f)
                {
                    Release(_leases[i].LeaseId);
                }
            }

            TryCollapse();
        }

        /// <summary>
        /// 关停兜底：全部租约作废并立即收起视觉。
        /// </summary>
        internal void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;
            for (var i = 0; i < _leases.Count; i++)
            {
                _leases[i].MarkDisposed();
            }

            _leases.Clear();
            if (_isShowing && _presenter != null)
            {
                _isShowing = false;
                _presenter.HideLoading();
            }
        }

        /// <summary>
        /// 收起门结算：计数归零且展示时长满足最短展示时收起；刷新载荷。
        /// </summary>
        private void TryCollapse()
        {
            if (_presenter == null)
            {
                return;
            }

            if (_leases.Count > 0)
            {
                if (_isShowing)
                {
                    _presenter.ShowLoading(new UILoadingVisual(_leases.Count, EUILayer.System));
                }

                return;
            }

            if (!_isShowing)
            {
                return;
            }

            if (_showElapsed >= _minDisplaySeconds)
            {
                _isShowing = false;
                _presenter.HideLoading();
            }
            // 未满足最短展示：保持展示，Tick 继续累计后在满足时收起。
        }

        /// <summary>
        /// 租约实现：Dispose 幂等，委托服务释放。
        /// </summary>
        private sealed class LoadingLease : IUILoadingLease
        {
            private readonly UILoadingService _service;
            private readonly CancellationTokenRegistration _cancelRegistration;
            private int _disposed;

            /// <inheritdoc />
            public int LeaseId { get; }

            /// <summary>获取超时剩余（unscaled 秒；不大于 0 不超时）。</summary>
            public float TimeoutRemaining { get; private set; }

            /// <summary>获取 Owner（级联释放键）。</summary>
            public object Owner { get; }

            /// <inheritdoc />
            public bool IsDisposed => _disposed != 0;

            /// <summary>
            /// 构造租约。
            /// </summary>
            /// <param name="service">所属服务；null 表示作废租约。</param>
            /// <param name="leaseId">租约编号；0 表示作废。</param>
            /// <param name="owner">Owner（级联释放键）。</param>
            /// <param name="timeout">超时秒数。</param>
            /// <param name="ct">调用方取消令牌。</param>
            /// <param name="disposed">是否初始即已作废。</param>
            public LoadingLease(UILoadingService service, int leaseId, object owner, float timeout,
                CancellationToken ct, bool disposed)
            {
                _service = service;
                LeaseId = leaseId;
                Owner = owner;
                TimeoutRemaining = timeout;
                _disposed = disposed ? 1 : 0;
                if (!disposed && ct.CanBeCanceled)
                {
                    _cancelRegistration = ct.Register(static state =>
                    {
                        var self = (LoadingLease)state;
                        self._service.Release(self.LeaseId);
                    }, this);
                }
            }

            /// <summary>
            /// 写回超时剩余。
            /// </summary>
            /// <param name="timeout">超时剩余。</param>
            public void SetTimeout(float timeout)
            {
                TimeoutRemaining = timeout;
            }

            /// <summary>
            /// 标记已释放（服务侧释放路径回写）：释放取消注册，避免租约被令牌长期持有。
            /// </summary>
            public void MarkDisposed()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0)
                {
                    return;
                }

                _cancelRegistration.Dispose();
            }

            /// <inheritdoc />
            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0)
                {
                    return;
                }

                _cancelRegistration.Dispose();
                _service.Release(LeaseId);
            }
        }
    }
}
