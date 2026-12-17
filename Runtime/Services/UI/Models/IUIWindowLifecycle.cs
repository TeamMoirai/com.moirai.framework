namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 窗口生命周期钩子：由 Core 在视图就绪、开启、关闭、停放、销毁和开窗失败时调用。
    /// </summary>
    public interface IUIWindowLifecycle
    {
        /// <summary>
        /// 后端视图装载完成、绑定作用域创建前调用。
        /// </summary>
        void OnViewReady(IUIView view);

        /// <summary>
        /// 静态数据填充：绑定作用域建立后、开窗过渡前调用；首次装载与停放复用均触发。
        /// </summary>
        /// <remarks>
        /// 与响应式绑定的 IUIWindowBinding.BindView 同批次派发，但不要求窗口实现绑定契约；
        /// 轻量中介/MVP/MVC 窗口在此统一做数据读取与填充，避免散落在 OnViewReady/OnOpened 两处，
        /// 也避免为纯静态填充而创建空转的 BindingContext。
        /// </remarks>
        void OnDataFill();

        /// <summary>
        /// 窗口完成开启或停放复用后调用。
        /// </summary>
        void OnOpened();

        /// <summary>
        /// 窗口进入关闭流程时调用。
        /// </summary>
        void OnClosing();

        /// <summary>
        /// 窗口停放、绑定解绑后调用。
        /// </summary>
        void OnParked();

        /// <summary>
        /// 窗口视图与绑定释放后调用。
        /// </summary>
        void OnDestroyed();

        /// <summary>
        /// 开窗装载或绑定失败、资源回滚后调用。
        /// </summary>
        void OnOpenFailed();
    }
}
