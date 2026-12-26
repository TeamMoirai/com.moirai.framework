using NUnit.Framework;
using UnityEngine;
using Moirai.Atropos.Input;
using IServiceLifecycle = Moirai.Atropos.IServiceLifecycle;

namespace Service.Input
{
    /// <summary>
    /// 后端级焦点联动：应用失焦/回焦经 <c>GameApp.onApplicationFocus</c> 驱动后端门控，焦点是独立压制位，不改写显式启用位。
    /// </summary>
    /// <remarks>
    /// 对焦订阅归后端基座（装配订阅 / 关停退订），每个后端各记各的焦点，不再有门面级的「失焦前记忆」。 <br />
    /// 回归 B6：旧实现把失焦换算成 <c>Enabled=false</c> 并在回焦时写回记忆值，会覆盖失焦期间业务的显式设置。 <br />
    /// 焦点事件一律经 <c>GameApp.InvokeApplicationFocus</c> 触发（生产触发路径）。
    /// </remarks>
    [TestFixture]
    public sealed class InputBackendFocusTests
    {
        private UIMobileInputBackend _handler;
        private IInputService _savedHandler;

        [SetUp]
        public void SetUp()
        {
            _savedHandler = InputService.Internal_PeekHandler();
            _handler = new UIMobileInputBackend();
            ((IServiceLifecycle)_handler).Initialize();
            InputService.Internal_UseHandler(_handler);
        }

        [TearDown]
        public void TearDown()
        {
            // 焦点广播是全局的：无论用例如何结束都回焦，避免把失焦状态泄漏给其他仍存活的后端
            RaiseFocus(true);
            ((IServiceLifecycle)_handler).Destroy();
            _handler = null;
            InputService.Internal_UseHandler(_savedHandler);
        }

        // 经 GameApp 的 internal 触发器派发（IVT 可见）：event 不可在声明类外直接 Invoke
        private static void RaiseFocus(bool hasFocus) => Moirai.Atropos.GameApp.InvokeApplicationFocus(hasFocus);

        [Test]
        public void FocusLoss_SuppressesInput_WithoutRewritingExplicitEnabled()
        {
            RaiseFocus(false);

            Assert.IsTrue(_handler.LockPlayerController, "失焦期间玩家输入应被压制");
            Assert.IsTrue(_handler.PreventInteractionUI, "失焦期间 UI 输入应被压制");
            Assert.IsFalse(_handler.GetButtonDown("Jump"), "失焦期间动作查询应降级");
            Assert.IsTrue(_handler.Enabled, "失焦不得改写显式启用位");

            RaiseFocus(true);

            Assert.IsFalse(_handler.LockPlayerController, "回焦后恢复接受输入");
        }

        [Test]
        public void ExplicitEnableDuringFocusLoss_SurvivesRegain()
        {
            _handler.Enabled = false;
            RaiseFocus(false);
            _handler.Enabled = true;

            RaiseFocus(true);

            Assert.IsTrue(_handler.Enabled, "回焦不得用失焦前的记忆覆盖失焦期间的显式启用");
            Assert.IsFalse(_handler.LockPlayerController, "回焦后应恢复接受输入");
        }

        [Test]
        public void ExplicitDisableDuringFocusLoss_SurvivesRegain()
        {
            RaiseFocus(false);
            _handler.Enabled = false;

            RaiseFocus(true);

            Assert.IsFalse(_handler.Enabled, "回焦不得把失焦期间的显式禁用覆盖回启用");
            Assert.IsTrue(_handler.LockPlayerController, "显式禁用在回焦后仍然生效");
        }

        [Test]
        public void RepeatedFocusGain_DoesNotTouchExplicitState()
        {
            _handler.Enabled = false;

            RaiseFocus(true);
            RaiseFocus(true);

            Assert.IsFalse(_handler.Enabled, "无焦点变化时不得写入处理器");
        }

        [Test]
        public void Focus_IsTrackedPerBackend_OtherBackendMemoryDoesNotBlock()
        {
            var other = new UIMobileInputBackend();
            ((IServiceLifecycle)other).Initialize();
            try
            {
                RaiseFocus(false);
                RaiseFocus(true);

                RaiseFocus(false);

                Assert.IsTrue(other.LockPlayerController, "另一后端同享全局焦点：失焦必须生效，不受先前处理器的焦点记忆屏蔽");
                Assert.IsTrue(_handler.LockPlayerController);
                Assert.IsTrue(_handler.Enabled);
            }
            finally
            {
                RaiseFocus(true);
                ((IServiceLifecycle)other).Destroy();
            }
        }

        [Test]
        public void Shutdown_UnsubscribesFocusEvents()
        {
            ((IServiceLifecycle)_handler).Destroy();

            RaiseFocus(false);

            Assert.IsFalse(_handler.LockPlayerController, "关停后焦点事件不得再触达后端");
        }

        [Test]
        public void ReinitializeAfterShutdown_ReceivesFocusEventsAgain()
        {
            ((IServiceLifecycle)_handler).Destroy();
            ((IServiceLifecycle)_handler).Initialize();

            RaiseFocus(false);

            Assert.IsTrue(_handler.LockPlayerController, "复活装配后对焦联动必须重新接线");
        }
    }
}
