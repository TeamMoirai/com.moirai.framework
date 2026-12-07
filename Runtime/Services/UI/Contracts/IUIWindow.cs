namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 强类型参数窗口契约：参数在视图装载前写入，停放重开时重新写入。
    /// </summary>
    /// <typeparam name="TArgs">只读开窗参数类型。</typeparam>
    public interface IUIWindow<TArgs> : IUIWindowLifecycle
    {
        /// <summary>
        /// 写入本次开窗参数。
        /// </summary>
        void SetArgs(TArgs args);
    }
}
