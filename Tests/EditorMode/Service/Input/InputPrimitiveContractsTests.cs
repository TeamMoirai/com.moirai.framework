using NUnit.Framework;
using UnityEngine;
using Inp = Moirai.Atropos.Input;

namespace Service.Input
{
    /// <summary>
    /// 输入模块基础值类型与状态机的契约测试：默认结构体安全、动作重复初始化归位、帧边沿序列与跨会话状态重置。
    /// </summary>
    [TestFixture]
    public sealed class InputPrimitiveContractsTests
    {
        [Test]
        public void InputActionKey_DefaultValue_IsSafeWithoutThrowing()
        {
            Assert.DoesNotThrow(() =>
            {
                var key = default(Inp.InputActionKey);
                Assert.IsFalse(key.HasGroup);
                Assert.AreEqual(string.Empty, key.ToFullName());
                _ = key.GetHashCode();
                Assert.IsTrue(key.Equals(default(Inp.InputActionKey)));
            });
        }

        [Test]
        public void BoolAction_ReinitializeAfterUse_ClearsRuntimeState()
        {
            var action = new Inp.BoolAction();
            action.Initialize();
            action.Value = true;
            action.Update(0.5f);

            Assert.IsTrue(action.Started);
            Assert.Greater(action.ActiveTime, 0f);

            action.Initialize();

            Assert.IsFalse(action.Value);
            Assert.IsFalse(action.Started);
            Assert.IsFalse(action.Canceled);
            Assert.AreEqual(0f, action.ActiveTime);
            Assert.AreEqual(0f, action.InactiveTime);
            Assert.AreEqual(0f, action.LastActiveTime);
            Assert.AreEqual(0f, action.LastInactiveTime);
            Assert.AreEqual(Mathf.Infinity, action.StartedElapsedTime);
            Assert.AreEqual(Mathf.Infinity, action.CanceledElapsedTime);
        }

        [Test]
        public void BoolAction_FrameSequence_MatchesEdgeContract()
        {
            var action = new Inp.BoolAction();
            action.Initialize();

            action.Reset();
            action.Value = true;
            action.Update(0.1f);
            Assert.IsTrue(action.Started);
            Assert.IsTrue(action.IsDown);
            Assert.IsFalse(action.IsPressed);
            Assert.AreEqual(0f, action.StartedElapsedTime);

            action.Reset();
            action.Value = true;
            action.Update(0.2f);
            Assert.IsFalse(action.Started);
            Assert.IsFalse(action.IsDown);
            Assert.IsTrue(action.IsPressed);
            Assert.AreEqual(0.2f, action.StartedElapsedTime, 1e-4f);

            action.Reset();
            action.Value = false;
            action.Update(0.3f);
            Assert.IsTrue(action.Canceled);
            Assert.IsTrue(action.IsUp);
            Assert.IsFalse(action.IsOff);

            action.Reset();
            action.Value = false;
            action.Update(0.4f);
            Assert.IsTrue(action.IsOff);
            Assert.IsFalse(action.IsUp);
        }

        [Test]
        public void InputStateMachine_ResetSessionState_ClearsEffectiveSuppression()
        {
            var state = new Inp.InputStateMachine();
            int suppressionNotifications = 0;
            state.onSuppressionChanged += () => suppressionNotifications++;

            state.LockPlayerController = true;
            state.PreventInteractionUI = true;
            state.SetUIModal(true);
            state.Enabled = false;
            Assert.IsTrue(state.IsPlayerInputSuppressed);
            Assert.IsTrue(state.IsUIInteractionSuppressed);

            state.ResetSessionState();

            Assert.IsTrue(state.Enabled);
            Assert.IsFalse(state.LockPlayerController);
            Assert.IsFalse(state.PreventInteractionUI);
            Assert.IsFalse(state.IsPlayerInputSuppressed);
            Assert.IsFalse(state.IsUIInteractionSuppressed);
            Assert.AreEqual(3, suppressionNotifications, "Lock/PreventUI 各翻转一次有效压制，模态与禁用重叠态不重复翻转，最终会话重置恢复一次");
        }

        [Test]
        public void BackendSessionReset_AfterSuppression_RestoresSessionDefaults()
        {
            // UIMobileInputBackend 无宏门控恒可编译，作三后端共同契约 IInputSessionResettable 的代表性实现
            var handler = new Inp.UIMobileInputBackend();
            handler.LockPlayerController = true;
            handler.PreventInteractionUI = true;
            handler.SetUIModal(true);
            handler.Enabled = false;
            Assert.IsFalse(handler.Enabled);

            ((Inp.IInputSessionResettable)handler).ResetSessionState();

            Assert.IsTrue(handler.Enabled, "会话复位必须恢复输入启用");
            Assert.IsFalse(handler.LockPlayerController, "会话复位必须清除玩家锁定压制位");
            Assert.IsFalse(handler.PreventInteractionUI, "会话复位必须清除 UI 交互压制位");
        }
    }
}
