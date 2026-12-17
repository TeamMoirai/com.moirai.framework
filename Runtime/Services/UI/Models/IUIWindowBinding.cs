namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 响应式绑定窗口契约：仅使用框架绑定的窗口实现。
    /// </summary>
    /// <remarks>
    /// 只有实现本契约的窗口才会创建 BindingContext 并收到 <see cref="BindView"/>； <br />
    /// StartScreen 式轻量中介、MVP、MVC 不实现，开窗零绑定分配；其静态数据填充改用 <c>IUIWindowLifecycle.OnDataFill</c>。
    /// </remarks>
    public interface IUIWindowBinding
    {
        /// <summary>
        /// 绑定作用域创建后调用；窗口在此建立 ViewModel 与视图绑定。
        /// </summary>
        void BindView(IUIView view, IBindingScope scope);
    }
}
