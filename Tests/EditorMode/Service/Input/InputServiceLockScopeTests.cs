using System;
using NUnit.Framework;
using Moirai.Atropos.Input;
using IServiceLifecycle = Moirai.Atropos.IServiceLifecycle;

namespace Service.Input
{
    /// <summary>
    /// 门面计数锁契约（<see cref="InputService.AcquirePlayerLock"/> / <see cref="InputService.AcquireUILock"/>）：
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
            Assert.IsFalse(InputService.LockPlayerController);

            using (InputService.AcquirePlayerLock())
            {
                Assert.IsTrue(InputService.LockPlayerController, "持有期间玩家上下文保持压制");
                Assert.IsFalse(InputService.PreventInteractionUI, "玩家锁不影响 UI 上下文");
            }

            Assert.IsFalse(InputService.LockPlayerController, "作用域结束即解除");
        }

        [Test]
        public void TwoOwners_ReleasedInAnyOrder_KeepLockUntilLastDispose()
        {
            var first = InputService.AcquirePlayerLock();
            var second = InputService.AcquirePlayerLock();

            first.Dispose();

            Assert.IsTrue(InputService.LockPlayerController, "另一持有者仍在，锁必须保持");

            second.Dispose();

            Assert.IsFalse(InputService.LockPlayerController, "全部释放后才解锁");
        }

        [Test]
        public void LockScope_DoesNotOverrideBooleanWriter()
        {
            InputService.LockPlayerController = true;
            var scope = InputService.AcquirePlayerLock();

            scope.Dispose();

            Assert.IsTrue(InputService.LockPlayerController, "布尔调用方自己置的锁不受作用域释放影响");
            InputService.LockPlayerController = false;
        }

        [Test]
        public void HandlerNotReady_ReturnsNoOpScope()
        {
            InputService.Internal_UseHandler(null);
            IDisposable scope = null;

            Assert.DoesNotThrow(() => scope = InputService.AcquireUILock());
            Assert.IsNotNull(scope, "未就绪也必须返回可释放的句柄，调用方无需判空");
            Assert.DoesNotThrow(() => scope.Dispose());
        }
    }
}
