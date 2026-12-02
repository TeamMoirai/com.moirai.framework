using System;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 统一输入协调器：只把输入交给最上层可交互窗口下的当前焦点目标。
    /// </summary>
    /// <remarks>
    /// Core 只消费统一命中结果；后端各自完成本地拾取并把焦点经 <see cref="UIFocusCoordinator"/> 上报。<br />
    /// 窗口与焦点目标的绑定收紧由后端控件桥（Task 7/8）完成后接入。
    /// </remarks>
    public sealed class UIInputCoordinator
    {
        /// <summary>焦点协调器。</summary>
        private readonly UIFocusCoordinator _focusCoordinator;

        /// <summary>顶层窗口提供者；由共享窗口栈或服务组合根接线。</summary>
        private readonly Func<UIWindow> _topWindowProvider;

        /// <summary>
        /// 构造输入协调器。
        /// </summary>
        /// <param name="focusCoordinator">焦点协调器。</param>
        /// <param name="topWindowProvider">顶层窗口提供者。</param>
        public UIInputCoordinator(UIFocusCoordinator focusCoordinator, Func<UIWindow> topWindowProvider)
        {
            _focusCoordinator = focusCoordinator ?? throw new ArgumentNullException(nameof(focusCoordinator));
            _topWindowProvider = topWindowProvider ?? throw new ArgumentNullException(nameof(topWindowProvider));
        }

        /// <summary>
        /// 投递一次输入事件：顶层窗口存在且可交互时交给当前焦点目标，否则丢弃。
        /// </summary>
        /// <param name="input">输入事件。</param>
        public void Dispatch(UIInputEvent input)
        {
            var top = _topWindowProvider();
            if (top == null || !top.Runtime.Interactable)
            {
                return;
            }

            var focus = _focusCoordinator.CurrentFocus;
            if (focus == null || !focus.OwnerHandle.Equals(top.Handle))
            {
                return;
            }

            focus.HandleInput(input);
        }
    }
}
