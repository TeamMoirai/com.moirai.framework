namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 保存窗口的运行期状态、显隐、交互、逻辑深度与生命周期代次，并按允许边表校验状态迁移。
    /// </summary>
    /// <remarks>
    /// 引用类型语义：Core 生命周期经 <see cref="UIWindow.Runtime"/> 原位迁移，
    /// 避免结构体拷贝导致的迁移丢失；初始状态恒为 <see cref="EUIWindowState.Loading"/>。
    /// </remarks>
    public sealed class UIWindowRuntimeState
    {
        private EUIWindowState _state = EUIWindowState.Loading;

        /// <summary>获取窗口生命周期状态。</summary>
        public EUIWindowState State => _state;

        /// <summary>获取或设置窗口是否可见。</summary>
        public bool Visible { get; set; }

        /// <summary>获取或设置窗口是否可交互。</summary>
        public bool Interactable { get; set; }

        /// <summary>获取或设置窗口逻辑深度。</summary>
        public int Depth { get; set; }

        /// <summary>获取或设置窗口生命周期代次。</summary>
        public ushort Generation { get; set; }

        /// <summary>
        /// 迁移到目标状态；非法迁移抛出 <see cref="UIException"/> 且不改变当前状态。
        /// </summary>
        /// <param name="next">目标状态。</param>
        public void TransitionTo(EUIWindowState next)
        {
            if (!CanTransition(next))
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UIWINDOWSTATE: 状态 {_state} 不允许迁移到 {next}。");
            }

            _state = next;
        }

        /// <summary>
        /// 判断从当前状态到目标状态的迁移是否在允许边表内。
        /// </summary>
        /// <param name="next">目标状态。</param>
        /// <returns>允许迁移时为真。</returns>
        private bool CanTransition(EUIWindowState next)
        {
            switch (_state)
            {
                case EUIWindowState.Loading:
                    return next is EUIWindowState.Ready or EUIWindowState.Failed
                        or EUIWindowState.Cancelled or EUIWindowState.Destroyed;
                case EUIWindowState.Ready:
                    return next is EUIWindowState.Opening or EUIWindowState.Destroyed
                        or EUIWindowState.Failed or EUIWindowState.Cancelled;
                case EUIWindowState.Opening:
                    return next is EUIWindowState.Opened or EUIWindowState.Closing or EUIWindowState.Destroyed
                        or EUIWindowState.Failed or EUIWindowState.Cancelled;
                case EUIWindowState.Opened:
                    return next is EUIWindowState.Closing or EUIWindowState.Destroyed
                        or EUIWindowState.Failed or EUIWindowState.Cancelled;
                case EUIWindowState.Closing:
                    return next is EUIWindowState.Parked or EUIWindowState.Destroyed;
                case EUIWindowState.Parked:
                    return next is EUIWindowState.Opening or EUIWindowState.Destroyed;
                default:
                    // Failed / Cancelled / Destroyed 为终态，无出边。
                    return false;
            }
        }
    }
}
