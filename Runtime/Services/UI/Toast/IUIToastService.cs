namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// Toast 服务契约：不抢焦点、不进页面历史、计时随 UI 服务 Tick。
    /// </summary>
    /// <remarks>
    /// 展示器未注入时 <see cref="Show"/> 为空操作；DismissAll 按作用域清理。
    /// </remarks>
    public interface IUIToastService
    {
        /// <summary>
        /// 展示/合并一个 Toast（同 Key 合并刷新时长与文案）。
        /// </summary>
        /// <param name="request">Toast 请求。</param>
        void Show(UIToastRequest request);

        /// <summary>
        /// 按作用域清理在屏与排队 Toast。
        /// </summary>
        /// <param name="scope">作用域。</param>
        /// <param name="owner">Owner（Owner 作用域必填）。</param>
        /// <param name="layer">层级（Layer 作用域必填）。</param>
        void Dismiss(EUIToastDismissScope scope, object owner = null, EUILayer layer = default);

        /// <summary>获取当前在屏数量（诊断用）。</summary>
        int ActiveCount { get; }
    }
}
