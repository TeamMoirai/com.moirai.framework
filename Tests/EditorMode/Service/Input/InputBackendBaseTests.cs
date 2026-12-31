using System;
using System.Runtime.Serialization;
using NUnit.Framework;
using UnityEngine;
using Moirai.Atropos.Input;
using IServiceLifecycle = Moirai.Atropos.IServiceLifecycle;
using Moirai.Atropos;

namespace Service.Input
{
    /// <summary>
    /// 输入后端共享基座的装配契约：经设置资产 SerializeReference 还原的后端不经构造器，运行期对象必须延迟创建。
    /// </summary>
    /// <remarks>
    /// 以 <see cref="FormatterServices.GetUninitializedObject"/> 模拟「构造器未执行」的还原实例（字段初始化器全部跳过）； <br />
    /// 基座行为（状态机接线、会话复位、关停失效钩子）经计数替身 <see cref="CountingInputBackend"/> 直接观测。
    /// </remarks>
    [TestFixture]
    public sealed class InputBackendBaseTests
    {
        [Test]
        public void UIMobile_RestoredWithoutConstructor_InitializesAndDegrades()
        {
            var handler = (UIMobileInputBackend)FormatterServices.GetUninitializedObject(typeof(UIMobileInputBackend));

            Assert.DoesNotThrow(() =>
            {
                ((IServiceLifecycle)handler).Initialize();
                Assert.IsTrue(handler.Enabled, "还原实例装配后输入应为启用");
                handler.LockPlayerController = true;
                Assert.IsTrue(handler.LockPlayerController);
                handler.ResetAllInputStates();
                Assert.IsFalse(handler.GetButtonDown("Fire"), "无注册组件的动作查询按默认值降级");
                Assert.AreEqual(Vector2.zero, handler.GetVector2("Move"));
                ((IServiceLifecycle)handler).Destroy();
            });
        }

        [Test]
        public void Counting_ReinitializeAfterShutdown_DoesNotAccumulateResetSubscriptions()
        {
            var handler = new CountingInputBackend();
            var lifecycle = (IServiceLifecycle)handler;
            lifecycle.Initialize();
            handler.LockPlayerController = true;
            Assert.AreEqual(1, handler.ResetCount);
            lifecycle.Destroy();

            lifecycle.Initialize();
            handler.LockPlayerController = false;
            handler.LockPlayerController = true;

            Assert.AreEqual(2, handler.ResetCount, "复活装配后一次进入压制只再请求一次重置（先摘后挂幂等）");
            Assert.AreEqual(2, handler.InitCount, "派生装配回调随每次装配各执行一次");
            Assert.AreEqual(1, handler.ShutdownCount, "派生释放回调随每次关停各执行一次");
        }

        [Test]
        public void Counting_ShutdownAfterBinding_InvalidatesFacadeSlot()
        {
            var handler = new CountingInputBackend();
            var lifecycle = (IServiceLifecycle)handler;
            lifecycle.Initialize();
            IInputService previous = InputService.Internal_UseBackend(handler);
            try
            {
                Assert.IsTrue(GameApp.IsAvailable<IInputService>(), "绑定测试替身后门面槽位应有效");

                lifecycle.Destroy();

                Assert.IsFalse(GameApp.IsAvailable<IInputService>(), "真实关停必须经基座失效钩子清空门面槽位");
            }
            finally
            {
                InputService.Internal_UseBackend(previous);
            }
        }

        /// <summary>
        /// 计数用后端替身：只记录基座驱动的装配/释放/重置次数，读取面恒返回默认值。
        /// </summary>
        /// <remarks>非 [Serializable]：避免被 ProviderDropdown 类型扫描收进生产资产候选。</remarks>
        private sealed class CountingInputBackend : InputBackend
        {
            private bool _isInitFailureArmed;

            public int ResetCount { get; private set; }
            public int InitCount { get; private set; }
            public int ShutdownCount { get; private set; }

            /// <summary>让下一次装配回调抛异常，用于验证装配失败后重试不累积订阅。</summary>
            public void ArmInitFailure() => _isInitFailureArmed = true;

            protected override void OnInitBackend()
            {
                InitCount++;
                if (!_isInitFailureArmed) return;
                _isInitFailureArmed = false;
                throw new InvalidOperationException("simulated init failure");
            }

            protected override void OnShutdownBackend() => ShutdownCount++;

            /// <inheritdoc />
            public override void ResetAllInputStates() => ResetCount++;

            /// <inheritdoc />
            public override bool GetButtonDown(string actionName, string actionGroup = "") => false;

            /// <inheritdoc />
            public override bool GetButtonUp(string actionName, string actionGroup = "") => false;

            /// <inheritdoc />
            public override bool GetBool(string actionName, string actionGroup = "") => false;

            /// <inheritdoc />
            public override float GetFloat(string actionName, string actionGroup = "") => 0f;

            /// <inheritdoc />
            public override Vector2 GetVector2(string actionName, string actionGroup = "") => Vector2.zero;

            /// <inheritdoc />
            public override bool GetMouseButtonDown(EMouseButton button) => false;

            /// <inheritdoc />
            public override bool GetMouseButtonUp(EMouseButton button) => false;

            /// <inheritdoc />
            public override bool GetMouseButtonPressed(EMouseButton button) => false;

            /// <inheritdoc />
            public override Vector2 GetMousePosition() => Vector2.zero;

            /// <inheritdoc />
            public override Vector2 GetScrollDelta() => Vector2.zero;
        }
    }
}
