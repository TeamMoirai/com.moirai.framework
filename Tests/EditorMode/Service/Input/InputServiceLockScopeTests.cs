using System;
using NUnit.Framework;
using Moirai.Atropos.Input;
using IServiceLifecycle = Moirai.Atropos.IServiceLifecycle;
using Moirai.Atropos;

namespace Service.Input
{
    /// <summary>
    /// 门面计数锁契约（<see cref="GameApp.Input.AcquirePlayerLock"/> / <see cref="GameApp.Input.AcquireUILock"/>）：
    /// 作用域配对释放、多个持有者互不覆盖、处理器未就绪时降级为空操作句柄。
    /// </summary>
    [TestFixture]
    public sealed class InputServiceLockScopeTests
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
            if (_handler != null)
            {
                ((IServiceLifecycle)_handler).Destroy();
                _handler = null;
            }

            InputService.Internal_UseHandler(_savedHandler);
        }

        [Test]
        public void PlayerLock_HeldWhileScopeAlive_ReleasedOnDispose()
        {
            Assert.IsFalse(GameApp.Input.LockPlayerController);

            using (GameApp.Input.AcquirePlayerLock())
            {
                Assert.IsTrue(GameApp.Input.LockPlayerController, "持有期间玩家上下文保持压制");
                Assert.IsFalse(GameApp.Input.PreventInteractionUI, "玩家锁不影响 UI 上下文");
            }

            Assert.IsFalse(GameApp.Input.LockPlayerController, "作用域结束即解除");
        }

        [Test]
        public void HandlerNotReady_ReturnsNoOpScope()
        {
            InputService.Internal_UseHandler(null);
            IDisposable scope = null;

            Assert.DoesNotThrow(() => scope = GameApp.Input.AcquireUILock());
            Assert.IsNotNull(scope, "未就绪也必须返回可释放的句柄，调用方无需判空");
            Assert.DoesNotThrow(() => scope.Dispose());
        }
    }
}
