using System;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 同步 UI 命令：门卫检查通过后直接调用执行器。
    /// </summary>
    public sealed class UICommand : IUICommand
    {
        /// <summary>执行器。</summary>
        private readonly Action _execute;

        /// <summary>可执行门卫；缺省恒真。</summary>
        private readonly Func<bool> _canExecute;

        /// <summary>获取命令是否已启用。</summary>
        public bool IsEnabled { get; internal set; } = true;

        /// <summary>
        /// 构造同步命令。
        /// </summary>
        /// <param name="execute">执行器。</param>
        /// <param name="canExecute">可执行门卫；缺省恒真。</param>
        public UICommand(Action execute, Func<bool> canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }

        /// <inheritdoc />
        public bool CanExecute => IsEnabled && (_canExecute?.Invoke() ?? true);

        /// <inheritdoc />
        public event Action CanExecuteChanged;

        /// <inheritdoc />
        public void Execute()
        {
            if (!CanExecute)
            {
                return;
            }

            _execute();
        }

        /// <summary>
        /// 手动触发可执行性变化通知（ViewModel 门卫变化时调用）。
        /// </summary>
        public void RaiseCanExecuteChanged()
        {
            CanExecuteChanged?.Invoke();
        }

        /// <summary>
        /// 设置命令启用状态并通知可执行性变化。
        /// </summary>
        public void SetEnabled(bool isEnabled)
        {
            IsEnabled = isEnabled;
            RaiseCanExecuteChanged();
        }
    }
}
