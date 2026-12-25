using System;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入状态机：Enabled / LockPlayerController / PreventInteractionUI / UIModal 的组合语义。
    /// </summary>
    /// <remarks>
    /// 状态组合与「进入压制态时请求重置输入」的副作用在此收敛，是独立于后端的可测单元。 <br />
    /// 后端 Handler 经组合持有（每实现类一份），抽象基类保持纯契约。 <br />
    /// 仅主线程。
    /// </remarks>
    internal sealed class InputStateMachine
    {
        /// <summary>
        /// 压制位标志——读位一律用 <c>(&amp; mask) != 0</c>，<c>Enum.HasFlag</c> 对实参装箱、违防装箱禁令。
        /// </summary>
        [Flags]
        private enum EInputStateFlags
        {
            None = 0,
            LockPlayerController = 1,
            PreventInteractionUI = 2,
        }

        private EInputStateFlags _stateFlags;
        private bool _hasUIModal;
        private bool _enabled = true;

        // 上一次对外广播时的有效压制态——仅在实际变化时触发 onSuppressionChanged
        private bool _lastPlayerSuppressed;
        private bool _lastUISuppressed;

        /// <summary>进入压制态（禁用/锁定/禁 UI）时触发——由持有方接线到后端的输入重置。</summary>
        public event Action onResetRequested;

        /// <summary>有效压制态（<see cref="IsPlayerInputSuppressed"/> 或 <see cref="IsUIInteractionSuppressed"/>）实际变化时触发。</summary>
        /// <remarks>由持有方接线到后端的上下文切换（如 Input System 的 Action Map 启用/禁用）。</remarks>
        public event Action onSuppressionChanged;

        /// <summary>有效玩家输入压制（未启用、锁定玩家控制器或 UI 模态的并集）。</summary>
        /// <remarks>与 <see cref="LockPlayerController"/> 读取同值，是压制语义的唯一权威出口。</remarks>
        public bool IsPlayerInputSuppressed => LockPlayerController;

        /// <summary>有效 UI 交互压制（未启用或禁止 UI 交互的并集）。</summary>
        /// <remarks>与 <see cref="PreventInteractionUI"/> 读取同值，是压制语义的唯一权威出口。</remarks>
        public bool IsUIInteractionSuppressed => PreventInteractionUI;

        /// <summary>获取或设置是否启用输入。</summary>
        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                RaiseTransition(!_enabled);
            }
        }

        /// <summary>获取或设置是否锁定玩家控制器（未启用或有 UI 模态时强制为 true）。</summary>
        public bool LockPlayerController
        {
            get => !_enabled || (_stateFlags & EInputStateFlags.LockPlayerController) != 0 || _hasUIModal;
            set
            {
                bool locked = (_stateFlags & EInputStateFlags.LockPlayerController) != 0;
                if (locked == value) return;
                if (value)
                    _stateFlags |= EInputStateFlags.LockPlayerController;
                else
                    _stateFlags &= ~EInputStateFlags.LockPlayerController;

                RaiseTransition(value);
            }
        }

        /// <summary>获取或设置是否禁止 UI 交互（未启用时强制为 true）。</summary>
        public bool PreventInteractionUI
        {
            get => !_enabled || (_stateFlags & EInputStateFlags.PreventInteractionUI) != 0;
            set
            {
                bool prevented = (_stateFlags & EInputStateFlags.PreventInteractionUI) != 0;
                if (prevented == value) return;
                if (value)
                    _stateFlags |= EInputStateFlags.PreventInteractionUI;
                else
                    _stateFlags &= ~EInputStateFlags.PreventInteractionUI;

                RaiseTransition(value);
            }
        }

        /// <summary>
        /// 设置 UI 模态状态（由 UI 服务同步到门面后转发至此）。
        /// </summary>
        /// <param name="hasModal">当前是否存在模态窗口。</param>
        /// <remarks>进入模态与进入其他压制态语义对齐：触发一次输入重置，清掉残留的按住状态；退出模态不重置。</remarks>
        public void SetUIModal(bool hasModal)
        {
            if (_hasUIModal == hasModal) return;
            _hasUIModal = hasModal;
            RaiseTransition(hasModal);
        }

        /// <summary>
        /// 重置为未压制的会话初值：清全部压制位并启用输入。
        /// </summary>
        /// <remarks>
        /// 关闭 Domain Reload 时后端实例由设置资产缓存、跨 Play 会话存活，上一会话的压制位不会随进程重置。 <br />
        /// 本方法只归位状态并按有效压制变化通知持有方对齐上下文 Map，不触发输入设备重置。 <br />
        /// 由 <see cref="InputSessionReset"/> 在会话入口统一调用；后端 OnInit 保留调用方预设状态，不在装配时归位。
        /// </remarks>
        public void ResetSessionState()
        {
            _stateFlags = 0;
            _hasUIModal = false;
            _enabled = true;
            NotifySuppressionChanged();
        }

        /// <summary>
        /// 统一派发压制迁移副作用：进入压制态先请求重置，并在重置回调异常时仍保证压制变更通知送达。
        /// </summary>
        private void RaiseTransition(bool requestReset)
        {
            if (!requestReset)
            {
                NotifySuppressionChanged();
                return;
            }

            try
            {
                onResetRequested?.Invoke();
            }
            finally
            {
                NotifySuppressionChanged();
            }
        }

        /// <summary>
        /// 有效压制态变化检测与广播——任何底层状态变更后调用，仅在实际变化时触发事件。
        /// </summary>
        private void NotifySuppressionChanged()
        {
            bool playerSuppressed = IsPlayerInputSuppressed;
            bool uiSuppressed = IsUIInteractionSuppressed;

            if (playerSuppressed == _lastPlayerSuppressed && uiSuppressed == _lastUISuppressed) return;

            _lastPlayerSuppressed = playerSuppressed;
            _lastUISuppressed = uiSuppressed;
            onSuppressionChanged?.Invoke();
        }
    }
}
