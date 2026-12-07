using System;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// ViewModel 激活守卫：命令与绑定在执行前确认 ViewModel 可用（未释放）；停用期间的可用性由命令的 CanExecute 表达。
    /// </summary>
    public static class ViewModelActivation
    {
        /// <summary>
        /// 确认 ViewModel 可执行：已释放即抛出 <see cref="ObjectDisposedException"/>。
        /// </summary>
        /// <param name="viewModel">待确认的 ViewModel。</param>
        public static void EnsureUsableViewModel(ViewModelBase viewModel)
        {
            if (viewModel == null)
            {
                throw new ArgumentNullException(nameof(viewModel));
            }

            if (viewModel.IsDisposed)
            {
                throw new ObjectDisposedException(viewModel.GetType().Name, "UIBIND005: ViewModel 已释放，不可执行命令或写入绑定。");
            }
        }
    }
}
