using System;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// UI 命令契约：门卫可执行性与执行入口。
    /// </summary>
    public interface IUICommand
    {
        /// <summary>获取命令是否已启用；停用期间不可执行。</summary>
        bool IsEnabled { get; }

        /// <summary>获取当前是否可执行。</summary>
        bool CanExecute { get; }

        /// <summary>可执行性变化事件：门卫或运行态翻转时触发。</summary>
        event Action CanExecuteChanged;

        /// <summary>
        /// 执行命令；门卫关闭时静默拒绝。
        /// </summary>
        void Execute();
    }
}
