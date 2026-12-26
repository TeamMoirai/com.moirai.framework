using System;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入门控：显式启用位、应用焦点、玩家锁 / UI 锁（裸标志 + 计数锁）与 UI 模态位的组合语义。
    /// </summary>
    /// <remarks>
    /// 读写口径：<see cref="LockPlayerController"/> / <see cref="PreventInteractionUI"/> 读有效值、写裸标志—— <br />
    /// 读取并入未启用 / 失焦 / 模态 / 计数锁的派生压制，写入只改调用方自己的那一位，多个调用方互不覆盖；
    /// 需要所有权的调用方改用计数锁（<see cref="InputLockScope.Acquire"/>，作用域释放）。 <br />
    /// 两个副作用事件：进入任一压制态（禁用、失焦、上锁、模态、首个计数锁）请求一次输入重置，回焦与解除不重置；
    /// 有效压制态实际翻转时广播一次。 <br />
    /// 由 <see cref="InputBackend"/> 共享基座组合持有（每后端实例一份）。仅主线程。
    /// </remarks>
    internal sealed class InputGate
    {
        /// <summary>
        /// 压制位标志——读位一律用 <c>(&amp; mask) != 0</c>，<c>Enum.HasFlag</c> 对实参装箱、违防装箱禁令。
        /// </summary>
        [Flags]
        private enum EInputGateFlags
        {
            None = 0,
            LockPlayerController = 1,
            PreventInteractionUI = 2,
            HasFocus = 4,
        }

        private EInputGateFlags _flags = EInputGateFlags.HasFocus;
        private bool _hasUIModal;
        private bool _enabled = true;
        private int _playerLockCount;
        private int _uiLockCount;
        private int _generation;

        // 上一次对外广播时的有效压制态——仅在实际变化时触发 onSuppressionChanged
        private bool _lastPlayerSuppressed;
        private bool _lastUISuppressed;

        /// <summary>当前门控世代：会话复位递增，用于让复位前取得的计数锁句柄失效。</summary>
        internal int Generation => _generation;

        /// <summary>进入压制态时触发——由持有方接线到后端的输入重置。</summary>
        public event Action onResetRequested;

        /// <summary>有效压制态（<see cref="IsPlayerInputSuppressed"/> 或 <see cref="IsUIInteractionSuppressed"/>）实际变化时触发。</summary>
        /// <remarks>由持有方接线到后端的上下文切换（如 Input System 的 Action Map 启用/禁用）。</remarks>
        public event Action onSuppressionChanged;

        /// <summary>是否接受输入：已启用且拥有应用焦点（不含上下文压制位）——动作类查询的硬门控判据。</summary>
        public bool IsAcceptingInput => _enabled && (_flags & EInputGateFlags.HasFocus) != 0;

        /// <summary>有效玩家输入压制（未启用、失焦、玩家锁或 UI 模态的并集）。</summary>
        /// <remarks>与 <see cref="LockPlayerController"/> 读取同值，是压制语义的唯一权威出口。</remarks>
        public bool IsPlayerInputSuppressed => LockPlayerController;

        /// <summary>有效 UI 交互压制（未启用、失焦或 UI 锁的并集）。</summary>
        /// <remarks>与 <see cref="PreventInteractionUI"/> 读取同值，是压制语义的唯一权威出口。</remarks>
        public bool IsUIInteractionSuppressed => PreventInteractionUI;

        /// <summary>获取或设置是否启用输入（显式位；应用焦点联动不改写本位，只并入有效压制）。</summary>
        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                RaiseTransition(!value);
            }
        }

        /// <summary>获取或设置是否锁定玩家控制器（未启用、失焦、被计数锁持有或有 UI 模态时强制为 true）。</summary>
        public bool LockPlayerController
        {
            get => !IsAcceptingInput || (_flags & EInputGateFlags.LockPlayerController) != 0 || _hasUIModal || _playerLockCount > 0;
            set
            {
                if (SetFlag(EInputGateFlags.LockPlayerController, value)) RaiseTransition(value);
            }
        }

        /// <summary>获取或设置是否禁止 UI 交互（未启用、失焦或被计数锁持有时强制为 true）。</summary>
        public bool PreventInteractionUI
        {
            get => !IsAcceptingInput || (_flags & EInputGateFlags.PreventInteractionUI) != 0 || _uiLockCount > 0;
            set
            {
                if (SetFlag(EInputGateFlags.PreventInteractionUI, value)) RaiseTransition(value);
            }
        }

        /// <summary>
        /// 设置应用焦点（由持有方接线 <see cref="GameApp.onApplicationFocus"/>）：失焦并入全部有效压制，回焦只撤掉焦点这一项。
        /// </summary>
        /// <param name="hasFocus">本次对焦真值，<c>false</c> 为失焦。</param>
        /// <remarks>重复的同向焦点事件被忽略；失焦请求一次输入重置，回焦不重置。</remarks>
        public void SetFocus(bool hasFocus)
        {
            if (SetFlag(EInputGateFlags.HasFocus, hasFocus)) RaiseTransition(!hasFocus);
        }

        /// <summary>
        /// 设置 UI 模态状态（由 UI 服务同步到后端）。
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
        /// 重置为未压制的会话初值：清全部压制位与计数锁、恢复焦点并启用输入。
        /// </summary>
        /// <remarks>
        /// 关闭 Domain Reload 时后端实例由设置资产缓存、跨 Play 会话存活，上一会话的压制位不会随进程重置。 <br />
        /// 本方法只归位状态并按有效压制变化通知持有方对齐上下文 Map，不触发输入设备重置； <br />
        /// 同时递增世代号，复位前取得的计数锁句柄残留释放为空操作，不扣减新世代计数。 <br />
        /// 由 <see cref="InputSessionReset"/> 在会话入口统一调用；后端装配保留调用方预设状态，不在装配时归位。
        /// </remarks>
        public void ResetSessionState()
        {
            _generation++;
            _flags = EInputGateFlags.HasFocus;
            _hasUIModal = false;
            _enabled = true;
            _playerLockCount = 0;
            _uiLockCount = 0;
            NotifySuppressionChanged();
        }

        /// <summary>
        /// 登记一层玩家计数锁：首个持有者触发一次输入重置，嵌套持有不重复请求。
        /// </summary>
        internal void AddPlayerLock()
        {
            bool entersSuppression = _playerLockCount == 0;
            _playerLockCount++;
            if (entersSuppression) RaiseTransition(true);
        }

        /// <summary>
        /// 撤销一层玩家计数锁；会话复位后残留的作用域释放不得把计数打成负数，也不得扣减新世代持有者的计数。
        /// </summary>
        /// <param name="generation">取得该层计数时的门控世代。</param>
        internal void ReleasePlayerLock(int generation)
        {
            if (generation != _generation) return;
            if (_playerLockCount == 0) return;
            _playerLockCount--;
            NotifySuppressionChanged();
        }

        /// <summary>
        /// 登记一层 UI 计数锁：首个持有者触发一次输入重置，嵌套持有不重复请求。
        /// </summary>
        internal void AddUILock()
        {
            bool entersSuppression = _uiLockCount == 0;
            _uiLockCount++;
            if (entersSuppression) RaiseTransition(true);
        }

        /// <summary>
        /// 撤销一层 UI 计数锁；会话复位后残留的作用域释放不得把计数打成负数，也不得扣减新世代持有者的计数。
        /// </summary>
        /// <param name="generation">取得该层计数时的门控世代。</param>
        internal void ReleaseUILock(int generation)
        {
            if (generation != _generation) return;
            if (_uiLockCount == 0) return;
            _uiLockCount--;
            NotifySuppressionChanged();
        }

        /// <summary>
        /// 写一个裸标志位；返回是否实际变化。
        /// </summary>
        private bool SetFlag(EInputGateFlags flag, bool value)
        {
            bool has = (_flags & flag) != 0;
            if (has == value) return false;
            if (value) _flags |= flag;
            else _flags &= ~flag;
            return true;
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
