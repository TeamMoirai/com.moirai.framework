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
        #region Enabled [启用]

        [Test]
        public void Enabled_SetFalse_FiresResetOnce()
        {
            _gate.Enabled = false;

            Assert.IsFalse(_gate.Enabled);
            Assert.AreEqual(1, _resetCount);
        }

        #endregion

        #region LockPlayerController [锁定玩家控制器]

        [Test]
        public void Lock_ForcedTrue_WhenDisabled()
        {
            _gate.Enabled = false;

            // 未启用时读取强制为 true（压制语义），且 setter 未被触碰
            Assert.IsTrue(_gate.LockPlayerController);
        }

        #endregion

        #region PreventInteractionUI [禁止 UI 交互]

        #endregion

        #region UIModal [UI 模态]

        [Test]
        public void UIModal_Enter_FiresResetOnce()
        {
            _gate.SetUIModal(true);

            Assert.AreEqual(1, _resetCount);
        }

        #endregion

        #region 应用焦点 [FOCUS]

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
        public void FocusLoss_Repeated_FiresResetOnce_AndRegainRestores()
        {
            // 关键回归：连续两次失焦时，第二次不得产生额外副作用
            _gate.SetFocus(false);
            _gate.SetFocus(false);

            Assert.AreEqual(1, _resetCount, "重复失焦事件被忽略");

            _gate.SetFocus(true);
            Assert.IsTrue(_gate.IsAcceptingInput, "回焦应恢复，而不是被第二次失焦污染");
        }

        #endregion

        #region 有效压制态与广播 [EFFECTIVE SUPPRESSION]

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

        #endregion

        #region 组合语义 [COMPOSITION]

        #endregion
    }
}
