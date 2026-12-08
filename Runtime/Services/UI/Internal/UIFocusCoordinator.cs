using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 统一焦点协调器：维护跨后端当前焦点与方向导航，不持有具体控件类型。
    /// </summary>
    /// <remarks>
    /// 焦点目标由各后端控件桥实现 <see cref="IUIFocusTarget"/>；失焦时通知原目标释放本地焦点。
    /// </remarks>
    public sealed class UIFocusCoordinator
    {
        /// <summary>当前焦点目标；无焦点为 <c>null</c>。</summary>
        private IUIFocusTarget _current;

        /// <summary>获取当前焦点目标；无焦点为 <c>null</c>。</summary>
        public IUIFocusTarget CurrentFocus => _current;

        /// <summary>
        /// 设置焦点：旧目标失焦、新目标获焦；同一目标不重复回调。
        /// </summary>
        /// <param name="target">焦点目标；传空等同清除焦点。</param>
        public void SetFocus(IUIFocusTarget target)
        {
            if (ReferenceEquals(_current, target))
            {
                return;
            }

            _current?.OnBlur();
            _current = target;
            target?.OnFocus();
        }

        /// <summary>
        /// 清除当前焦点并通知原目标失焦。
        /// </summary>
        public void ClearFocus()
        {
            if (_current == null)
            {
                return;
            }

            _current.OnBlur();
            _current = null;
        }

        /// <summary>
        /// 按方向移动焦点：向当前目标询问邻位，邻位可获焦时迁移，否则保持。
        /// </summary>
        /// <param name="direction">导航方向。</param>
        public void Move(UIInputDirection direction)
        {
            var next = _current?.GetNext(direction);
            if (next == null || !next.IsFocusable)
            {
                return;
            }

            if (_current != null && !next.OwnerHandle.Equals(_current.OwnerHandle))
            {
                return;
            }

            SetFocus(next);
        }
    }
}
