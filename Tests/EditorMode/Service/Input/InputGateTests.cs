using System;
using Moirai.Atropos.Input;
using NUnit.Framework;

namespace Service.Input
{
    /// <summary>
    /// 输入门控（<see cref="InputGate"/>）组合语义单元测试：显式启用位 / 应用焦点 / 玩家锁 / UI 锁 / UI 模态的边沿触发、
    /// 「读有效值、写裸标志」、计数锁所有权，以及进入压制态时 <c>onResetRequested</c> 的副作用收敛。
    /// </summary>
    /// <remarks>
    /// 幂等赋值不重复触发；未启用或失焦时两项读取强制为 true；应用焦点是独立压制位，不改写显式启用位（回归 B6）。 <br />
    /// 纯逻辑测试，不依赖 Unity 场景与输入后端。
    /// </remarks>
    [TestFixture]
    public sealed class InputGateTests
    {
        private InputGate _gate;
        private int _resetCount;

        [SetUp]
        public void SetUp()
        {
            _gate = new InputGate();
            _resetCount = 0;
            _gate.onResetRequested += () => _resetCount++;
        }

        private static InputLockScope AcquirePlayerLock(InputGate gate) => InputLockScope.Acquire(gate, EInputLockKind.Player);
        private static InputLockScope AcquireUILock(InputGate gate) => InputLockScope.Acquire(gate, EInputLockKind.UI);

        #region Enabled [启用]

        [Test]
        public void Enabled_DefaultsToTrue()
        {
            Assert.IsTrue(_gate.Enabled);
            Assert.IsTrue(_gate.IsAcceptingInput);
            Assert.AreEqual(0, _resetCount);
        }

        [Test]
        public void Enabled_SetFalse_FiresResetOnce()
        {
            _gate.Enabled = false;

            Assert.IsFalse(_gate.Enabled);
            Assert.AreEqual(1, _resetCount);
        }

        [Test]
        public void Enabled_IdempotentSet_DoesNotFireReset()
        {
            _gate.Enabled = false;
            _gate.Enabled = false;

            Assert.AreEqual(1, _resetCount);
        }

        [Test]
        public void Enabled_RestoreTrue_DoesNotFireReset()
        {
            _gate.Enabled = false;
            _resetCount = 0;

            _gate.Enabled = true;

            Assert.AreEqual(0, _resetCount);
        }

        #endregion

        #region LockPlayerController [锁定玩家控制器]

        [Test]
        public void Lock_SetTrue_FiresResetOnce()
        {
            _gate.LockPlayerController = true;

            Assert.IsTrue(_gate.LockPlayerController);
            Assert.AreEqual(1, _resetCount);
        }

        [Test]
        public void Lock_SetFalse_DoesNotFireReset()
        {
            _gate.LockPlayerController = true;
            _resetCount = 0;

            _gate.LockPlayerController = false;

            Assert.IsFalse(_gate.LockPlayerController);
            Assert.AreEqual(0, _resetCount);
        }

        [Test]
        public void Lock_ForcedTrue_WhenDisabled()
        {
            _gate.Enabled = false;

            // 未启用时读取强制为 true（压制语义），且 setter 未被触碰
            Assert.IsTrue(_gate.LockPlayerController);
        }

        [Test]
        public void Lock_ForcedTrue_WhileUIModal()
        {
            _gate.SetUIModal(true);

            Assert.IsTrue(_gate.LockPlayerController);
        }

        #endregion

        #region PreventInteractionUI [禁止 UI 交互]

        [Test]
        public void PreventUI_SetTrue_FiresResetOnce()
        {
            _gate.PreventInteractionUI = true;

            Assert.IsTrue(_gate.PreventInteractionUI);
            Assert.AreEqual(1, _resetCount);
        }

        [Test]
        public void PreventUI_ForcedTrue_WhenDisabled()
        {
            _gate.Enabled = false;

            Assert.IsTrue(_gate.PreventInteractionUI);
        }

        #endregion

        #region UIModal [UI 模态]

        [Test]
        public void UIModal_Enter_FiresResetOnce()
        {
            _gate.SetUIModal(true);

            Assert.AreEqual(1, _resetCount);
        }

        [Test]
        public void UIModal_Exit_DoesNotFireReset()
        {
            // 退出模态不重置——玩家可能正合法按住输入
            _gate.SetUIModal(true);
            _resetCount = 0;

            _gate.SetUIModal(false);

            Assert.AreEqual(0, _resetCount);
        }

        [Test]
        public void UIModal_IdempotentEnter_DoesNotFireResetAgain()
        {
            _gate.SetUIModal(true);
            _gate.SetUIModal(true);

            Assert.AreEqual(1, _resetCount);
        }

        [Test]
        public void UIModal_IdempotentExit_DoesNotFireReset()
        {
            _gate.SetUIModal(false);
            _gate.SetUIModal(false);

            Assert.AreEqual(0, _resetCount);
        }

        #endregion

        #region 应用焦点 [FOCUS]

        [Test]
        public void Focus_InitialGain_IsIgnored()
        {
            int count = 0;
            _gate.onSuppressionChanged += () => count++;

            _gate.SetFocus(true);

            // 初始即有焦点：重复的 ApplicationFocus 不改写任何状态
            Assert.IsTrue(_gate.IsAcceptingInput);
            Assert.AreEqual(0, _resetCount);
            Assert.AreEqual(0, count);
        }

        [Test]
        public void FocusLoss_SuppressesBoth_KeepsExplicitEnabled()
        {
            _gate.SetFocus(false);

            Assert.IsFalse(_gate.IsAcceptingInput);
            Assert.IsTrue(_gate.Enabled, "失焦不改写显式启用位");
            Assert.IsTrue(_gate.IsPlayerInputSuppressed);
            Assert.IsTrue(_gate.IsUIInteractionSuppressed);
            Assert.AreEqual(1, _resetCount, "失焦请求一次输入重置");
        }

        [Test]
        public void FocusGain_RestoresAcceptingInput()
        {
            _gate.SetFocus(false);
            _resetCount = 0;

            _gate.SetFocus(true);

            Assert.IsTrue(_gate.IsAcceptingInput);
            Assert.AreEqual(0, _resetCount, "回焦不重置");
        }

        [Test]
        public void FocusGain_KeepsExplicitDisabled()
        {
            _gate.Enabled = false;
            _gate.SetFocus(false);

            _gate.SetFocus(true);

            Assert.IsFalse(_gate.IsAcceptingInput, "失焦前已显式禁用，回焦不得复活输入");
        }

        [Test]
        public void FocusLoss_Repeated_FiresResetOnce_AndRegainRestores()
        {
            // 关键回归：连续两次失焦时，第二次不得产生额外副作用
            _gate.SetFocus(false);
            _gate.SetFocus(false);

            Assert.AreEqual(1, _resetCount, "重复失焦事件被忽略");

            _gate.SetFocus(true);
            Assert.IsTrue(_gate.IsAcceptingInput, "回焦应恢复，而不是被第二次失焦污染");
        }

        [Test]
        public void FocusGain_Repeated_DoesNotNotify()
        {
            _gate.SetFocus(false);
            _gate.SetFocus(true);
            int count = 0;
            _gate.onSuppressionChanged += () => count++;

            _gate.SetFocus(true);

            Assert.AreEqual(0, count, "已回焦，再来一次 ApplicationFocus 不应广播");
        }

        [Test]
        public void ExplicitEnableDuringFocusLoss_SurvivesRegain()
        {
            _gate.Enabled = false;
            _gate.SetFocus(false);
            _gate.Enabled = true;

            _gate.SetFocus(true);

            Assert.IsTrue(_gate.IsAcceptingInput, "回焦不得用失焦前的记忆覆盖失焦期间的显式启用");
        }

        [Test]
        public void ExplicitDisableDuringFocusLoss_SurvivesRegain()
        {
            _gate.SetFocus(false);
            _gate.Enabled = false;

            _gate.SetFocus(true);

            Assert.IsFalse(_gate.IsAcceptingInput, "回焦不得把失焦期间的显式禁用覆盖回启用");
        }

        [Test]
        public void ResetSessionState_RestoresFocus()
        {
            _gate.Enabled = false;
            _gate.SetFocus(false);
            _gate.ResetSessionState();

            // 重置后视为有焦点：重复 gain 不广播；随后 loss 应重新生效
            Assert.IsTrue(_gate.IsAcceptingInput);
            int count = 0;
            _gate.onSuppressionChanged += () => count++;
            _gate.SetFocus(true);
            Assert.AreEqual(0, count);
            _gate.SetFocus(false);
            Assert.IsFalse(_gate.IsAcceptingInput);
        }

        #endregion

        #region 有效压制态与广播 [EFFECTIVE SUPPRESSION]

        [Test]
        public void Suppression_Defaults_NoneSuppressed()
        {
            Assert.IsFalse(_gate.IsPlayerInputSuppressed);
            Assert.IsFalse(_gate.IsUIInteractionSuppressed);
        }

        [Test]
        public void Suppression_Disable_SuppressesBoth()
        {
            _gate.Enabled = false;

            Assert.IsTrue(_gate.IsPlayerInputSuppressed);
            Assert.IsTrue(_gate.IsUIInteractionSuppressed);
        }

        [Test]
        public void Suppression_Lock_SuppressesPlayerOnly()
        {
            _gate.LockPlayerController = true;

            Assert.IsTrue(_gate.IsPlayerInputSuppressed);
            Assert.IsFalse(_gate.IsUIInteractionSuppressed);
        }

        [Test]
        public void Suppression_PreventUI_SuppressesUIOnly()
        {
            _gate.PreventInteractionUI = true;

            Assert.IsTrue(_gate.IsUIInteractionSuppressed);
            Assert.IsFalse(_gate.IsPlayerInputSuppressed);
        }

        [Test]
        public void Suppression_UIModal_SuppressesPlayerOnly()
        {
            _gate.SetUIModal(true);

            Assert.IsTrue(_gate.IsPlayerInputSuppressed);
            Assert.IsFalse(_gate.IsUIInteractionSuppressed);
        }

        [Test]
        public void SuppressionChanged_FiresOnEveryEffectiveFlip()
        {
            int count = 0;
            _gate.onSuppressionChanged += () => count++;

            _gate.LockPlayerController = true;    // 玩家压制 false→true
            _gate.LockPlayerController = false;   // 恢复 true→false
            _gate.SetUIModal(true);               // 玩家压制 false→true
            _gate.SetUIModal(false);              // 恢复
            _gate.Enabled = false;                // 双压制 false→true（一次广播）
            _gate.Enabled = true;                 // 恢复

            Assert.AreEqual(6, count);
        }

        [Test]
        public void SuppressionChanged_IdempotentSets_DoNotFire()
        {
            int count = 0;
            _gate.onSuppressionChanged += () => count++;

            _gate.Enabled = true;
            _gate.LockPlayerController = false;
            _gate.PreventInteractionUI = false;
            _gate.SetUIModal(false);

            Assert.AreEqual(0, count);
        }

        [Test]
        public void SuppressionChanged_OverlappingStates_FiresOnlyOnEffectiveFlip()
        {
            // 锁定 + 模态同压玩家：解除其一仍处压制不应广播，全部解除才广播
            int count = 0;
            _gate.LockPlayerController = true;
            _gate.SetUIModal(true);
            _gate.onSuppressionChanged += () => count++;

            _gate.LockPlayerController = false;
            Assert.AreEqual(0, count);
            Assert.IsTrue(_gate.IsPlayerInputSuppressed);

            _gate.SetUIModal(false);
            Assert.AreEqual(1, count);
            Assert.IsFalse(_gate.IsPlayerInputSuppressed);
        }

        #endregion

        #region 计数锁 [COUNTED LOCKS]

        [Test]
        public void PlayerLock_Held_SuppressesPlayerOnly_AndRequestsResetOnce()
        {
            var scope = AcquirePlayerLock(_gate);

            Assert.IsTrue(_gate.IsPlayerInputSuppressed);
            Assert.IsTrue(_gate.LockPlayerController, "计数锁并入 LockPlayerController 的有效读取");
            Assert.IsFalse(_gate.IsUIInteractionSuppressed);
            Assert.AreEqual(1, _resetCount, "首个持有者请求一次输入重置");

            scope.Dispose();

            Assert.IsFalse(_gate.IsPlayerInputSuppressed, "释放后解除压制");
            Assert.AreEqual(1, _resetCount, "解除不重置");
        }

        [Test]
        public void UILock_Held_SuppressesUIOnly()
        {
            var scope = AcquireUILock(_gate);

            Assert.IsTrue(_gate.IsUIInteractionSuppressed);
            Assert.IsTrue(_gate.PreventInteractionUI);
            Assert.IsFalse(_gate.IsPlayerInputSuppressed);
            Assert.AreEqual(1, _resetCount);

            scope.Dispose();

            Assert.IsFalse(_gate.IsUIInteractionSuppressed);
        }

        [Test]
        public void Lock_Nested_StaysSuppressedUntilLastRelease()
        {
            var first = AcquirePlayerLock(_gate);
            var second = AcquirePlayerLock(_gate);

            Assert.AreEqual(1, _resetCount, "嵌套持有不重复请求重置");

            first.Dispose();
            Assert.IsTrue(_gate.IsPlayerInputSuppressed, "仍有一层持有，保持压制");

            second.Dispose();
            Assert.IsFalse(_gate.IsPlayerInputSuppressed, "全部释放后才解除");
        }

        [Test]
        public void Lock_DisposeTwice_ReleasesOnlyOnce()
        {
            var first = AcquirePlayerLock(_gate);
            var second = AcquirePlayerLock(_gate);

            first.Dispose();
            first.Dispose();

            Assert.IsTrue(_gate.IsPlayerInputSuppressed, "重复释放不得多减一层");
        }

        [Test]
        public void Lock_BooleanWriter_CannotClearAnotherOwnersLock()
        {
            // 回归 B7：布尔写入清不掉别人持有的计数锁
            using (AcquirePlayerLock(_gate))
            {
                _gate.LockPlayerController = false;

                Assert.IsTrue(_gate.IsPlayerInputSuppressed, "计数锁仍被持有，写 false 不得解除压制");
            }

            Assert.IsFalse(_gate.IsPlayerInputSuppressed);
        }

        [Test]
        public void Lock_Release_DoesNotTouchRawFlag()
        {
            // 计数锁只增减自己那一层：释放后调用方自己置的裸标志保持原样
            _gate.LockPlayerController = true;
            var scope = AcquirePlayerLock(_gate);

            scope.Dispose();

            Assert.IsTrue(_gate.LockPlayerController, "调用方自己置的锁不受计数锁释放影响");
            Assert.IsFalse(_gate.IsUIInteractionSuppressed);
        }

        [Test]
        public void Lock_NoneScope_IsNoOp()
        {
            Assert.DoesNotThrow(() =>
            {
                InputLockScope.None.Dispose();
                InputLockScope.None.Dispose();
            });
            Assert.IsFalse(_gate.IsPlayerInputSuppressed);
        }

        [Test]
        public void ResetSessionState_ClearsLocks_StaleScopeReleaseIsHarmless()
        {
            var scope = AcquirePlayerLock(_gate);

            _gate.ResetSessionState();

            Assert.IsFalse(_gate.IsPlayerInputSuppressed, "会话复位清空计数锁");
            Assert.DoesNotThrow(() => scope.Dispose(), "复位后残留的作用域释放不得把计数打成负数");
            Assert.IsFalse(_gate.IsPlayerInputSuppressed);
        }

        [Test]
        public void ResetSessionState_StalePlayerScopeRelease_DoesNotReleaseNewGenerationLock()
        {
            var stale = AcquirePlayerLock(_gate);
            _gate.ResetSessionState();
            var fresh = AcquirePlayerLock(_gate);

            stale.Dispose();

            Assert.IsTrue(_gate.IsPlayerInputSuppressed, "旧世代作用域释放不得扣减新世代持有者的计数");
            fresh.Dispose();
            Assert.IsFalse(_gate.IsPlayerInputSuppressed, "新世代作用域释放后才解除压制");
        }

        [Test]
        public void ResetSessionState_StaleUIScopeRelease_DoesNotReleaseNewGenerationLock()
        {
            var stale = AcquireUILock(_gate);
            _gate.ResetSessionState();
            var fresh = AcquireUILock(_gate);

            stale.Dispose();

            Assert.IsTrue(_gate.IsUIInteractionSuppressed, "旧世代 UI 作用域释放不得扣减新世代持有者的计数");
            fresh.Dispose();
            Assert.IsFalse(_gate.IsUIInteractionSuppressed, "新世代 UI 作用域释放后才解除压制");
        }

        #endregion

        #region 组合语义 [COMPOSITION]

        [Test]
        public void Composition_DisableThenLockSetterUnchanged_RestoreKeepsUnlocked()
        {
            // 未启用时 Lock 读取被强制为 true，但不改写底层 setter 状态——
            // 重新启用后应回到未锁定，而不是被"传染"为锁定
            _gate.Enabled = false;
            Assert.IsTrue(_gate.LockPlayerController);

            _gate.Enabled = true;

            Assert.IsFalse(_gate.LockPlayerController);
        }

        [Test]
        public void Composition_MultipleSuppressStates_FiresResetPerTransition()
        {
            _gate.LockPlayerController = true;
            _gate.PreventInteractionUI = true;
            _gate.Enabled = false;

            Assert.AreEqual(3, _resetCount);
        }

        #endregion
    }
}
