using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 窗口栈条目：窗口实例与其入栈时的模态档快照成对。
    /// </summary>
    public sealed class UIWindowEntry
    {
        /// <summary>窗口实例。</summary>
        public UIWindow Window { get; }

        /// <summary>入栈时的模态档快照。</summary>
        public bool IsModal { get; }

        /// <summary>
        /// 构造栈条目。
        /// </summary>
        /// <param name="window">窗口实例。</param>
        /// <param name="isModal">入栈时的模态档。</param>
        public UIWindowEntry(UIWindow window, bool isModal)
        {
            Window = window;
            IsModal = isModal;
        }
    }
}
