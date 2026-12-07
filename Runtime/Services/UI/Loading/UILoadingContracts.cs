using System;
using System.Threading;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// Loading 请求：Owner（级联释放键）、层级、超时与调用方取消令牌。
    /// </summary>
    public sealed class UILoadingRequest
    {
        /// <summary>获取 Owner（页面/系统所有者；页面销毁经 ReleaseOwner 级联释放）。</summary>
        public object Owner { get; }

        /// <summary>获取目标层级。</summary>
        public EUILayer Layer { get; }

        /// <summary>获取超时秒数（unscaled）；不大于 0 表示不超时。</summary>
        public float TimeoutSeconds { get; }

        /// <summary>获取调用方取消令牌；取消即释放本租约。</summary>
        public CancellationToken CancellationToken { get; }

        /// <summary>
        /// 构造 Loading 请求。
        /// </summary>
        /// <param name="owner">Owner。</param>
        /// <param name="layer">目标层级。</param>
        /// <param name="timeoutSeconds">超时秒数；不大于 0 不超时。</param>
        /// <param name="cancellationToken">调用方取消令牌。</param>
        public UILoadingRequest(object owner = null, EUILayer layer = EUILayer.System,
            float timeoutSeconds = 0f, CancellationToken cancellationToken = default)
        {
            Owner = owner;
            Layer = layer;
            TimeoutSeconds = timeoutSeconds;
            CancellationToken = cancellationToken;
        }
    }

    /// <summary>
    /// Loading 租约：引用计数句柄，Dispose 幂等（异常/页面销毁/取消/关停四路收口）。
    /// </summary>
    public interface IUILoadingLease : IDisposable
    {
        /// <summary>获取租约编号。</summary>
        int LeaseId { get; }

        /// <summary>获取是否已释放（幂等判定）。</summary>
        bool IsDisposed { get; }
    }

    /// <summary>
    /// Loading 服务契约：引用计数归零才收起视觉；ReleaseOwner 页面销毁级联。
    /// </summary>
    public interface IUILoadingService
    {
        /// <summary>
        /// 获取一个 Loading 租约；首个租约触发视觉展示。
        /// </summary>
        /// <param name="request">Loading 请求。</param>
        /// <returns>租约；关停后返回已释放租约。</returns>
        IUILoadingLease Acquire(UILoadingRequest request);

        /// <summary>
        /// 释放指定 Owner 的全部租约（页面销毁级联）。
        /// </summary>
        /// <param name="owner">页面/系统所有者。</param>
        void ReleaseOwner(object owner);

        /// <summary>获取当前引用计数。</summary>
        int ActiveCount { get; }

        /// <summary>获取是否正在展示 Loading 视觉。</summary>
        bool IsShowing { get; }
    }
}
