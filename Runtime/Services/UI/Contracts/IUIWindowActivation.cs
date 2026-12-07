namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 窗口激活钩子：由 Core 在开启、停放、销毁时调用；窗口转发给自身 ViewModel。
    /// </summary>
    /// <remarks>
    /// Core 只认本接口，不持有任何 ViewModel；窗口以覆写转发，激活幂等由 ViewModel 自身保证。 <br />
    /// 停放停用但保留 VM 与窗口字段；销毁先停用再释放。
    /// </remarks>
    public interface IUIWindowActivation
    {
        /// <summary>
        /// 窗口完成开启或停放复用后调用；转发给 ViewModel 的 Activate。
        /// </summary>
        void OnActivated();

        /// <summary>
        /// 窗口停放（VM 保留）时调用；转发给 ViewModel 的 Deactivate。
        /// </summary>
        void OnDeactivated();

        /// <summary>
        /// 窗口销毁（VM 释放）时调用；转发给 ViewModel 的 Dispose。
        /// </summary>
        void OnWindowDisposed();
    }
}
