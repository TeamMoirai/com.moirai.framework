using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Toast
{
    /// <summary>
    /// Toast 服务：合并、同屏上限、优先级挤占与 Tick 时基到期。
    /// </summary>
    /// <remarks>
    /// 不抢焦点、不进页面历史；暂停冻结由 UI 服务传入 0 增量实现；展示器未注入时全部为空操作。
    /// </remarks>
    public sealed class UIToastService : IUIToastService
    {
        /// <summary>调度核心。</summary>
        private readonly UIToastQueue _queue;

        /// <summary>
        /// 构造 Toast 服务。
        /// </summary>
        /// <param name="presenter">Toast 展示器；空表示无视觉呈现能力。</param>
        /// <param name="maxOnScreen">同屏上限；不小于 1。</param>
        /// <param name="defaultDuration">默认时长（unscaled 秒）。</param>
        public UIToastService(IUIToastPresenter presenter, int maxOnScreen = 4, float defaultDuration = 3f)
        {
            _queue = new UIToastQueue(
                presenter == null
                    ? NoopSink.Instance
                    : new PresenterSink(presenter),
                maxOnScreen, defaultDuration);
        }

        /// <inheritdoc />
        public void Show(UIToastRequest request)
        {
            _queue.Enqueue(request);
        }

        /// <inheritdoc />
        public void Dismiss(EUIToastDismissScope scope, object owner = null, EUILayer layer = default)
        {
            _queue.Dismiss(scope, owner, layer);
        }

        /// <inheritdoc />
        public int ActiveCount => _queue.ActiveCount;

        /// <summary>
        /// 推进计时（UI 服务 Tick；暂停期间传 0 冻结）。
        /// </summary>
        /// <param name="realElapseSeconds">真实秒增量。</param>
        internal void Tick(float realElapseSeconds)
        {
            _queue.Tick(realElapseSeconds);
        }

        /// <summary>
        /// 清空当前全部（主场景切换/低内存）；服务仍可接受新展示。
        /// </summary>
        internal void ClearAll()
        {
            _queue.ClearAll();
        }

        /// <summary>
        /// 关停兜底：清空全部并永久拒绝新展示。
        /// </summary>
        internal void Shutdown()
        {
            _queue.Shutdown();
        }

        /// <summary>
        /// 空通知汇（未注入展示器）。
        /// </summary>
        private sealed class NoopSink : UIToastQueue.IUIToastSink
        {
            /// <summary>共享单例。</summary>
            public static readonly NoopSink Instance = new NoopSink();

            /// <inheritdoc />
            public void OnShown(UIToastVisual toast)
            {
            }

            /// <inheritdoc />
            public void OnDismissed(int toastId)
            {
            }
        }

        /// <summary>
        /// 展示器映射汇。
        /// </summary>
        private sealed class PresenterSink : UIToastQueue.IUIToastSink
        {
            private readonly IUIToastPresenter _presenter;

            public PresenterSink(IUIToastPresenter presenter)
            {
                _presenter = presenter;
            }

            /// <inheritdoc />
            public void OnShown(UIToastVisual toast)
            {
                _presenter.ShowToast(toast);
            }

            /// <inheritdoc />
            public void OnDismissed(int toastId)
            {
                _presenter.DismissToast(toastId);
            }
        }
    }
}
