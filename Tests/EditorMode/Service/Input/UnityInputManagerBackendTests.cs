#if ENABLE_LEGACY_INPUT_MANAGER
using System.Runtime.Serialization;
using NUnit.Framework;
using UnityEngine;
using Moirai.Atropos.Input;
using IServiceLifecycle = Moirai.Atropos.IServiceLifecycle;

namespace Service.Input
{
    /// <summary>
    /// 旧版 Input Manager 后端的装配契约：与另两个后端共享基座 <see cref="InputBackend"/>，还原实例不经构造器也必须可装配、可降级。
    /// </summary>
    /// <remarks>
    /// 仅在定义 ENABLE_LEGACY_INPUT_MANAGER（Active Input Handling 为旧版或 Both）的工程参与编译； <br />
    /// 读取面只验证「未注册动作按默认值降级」，不依赖具体轴配置。
    /// </remarks>
    [TestFixture]
    public sealed class UnityInputManagerBackendTests
    {
        private const string UNREGISTERED_ACTION = "__MoiraiUnregisteredAction__";

        [Test]
        public void RestoredWithoutConstructor_InitializesAndDegrades()
        {
            var handler = (UnityInputManagerBackend)FormatterServices.GetUninitializedObject(typeof(UnityInputManagerBackend));

            Assert.DoesNotThrow(() =>
            {
                ((IServiceLifecycle)handler).Initialize();
                Assert.IsTrue(handler.Enabled, "还原实例装配后输入应为启用");
                handler.LockPlayerController = true;
                Assert.IsTrue(handler.LockPlayerController);
                handler.ResetSessionState();
                Assert.IsFalse(handler.LockPlayerController, "会话复位必须清除玩家锁定压制位");
                Assert.IsFalse(handler.GetButtonDown(UNREGISTERED_ACTION), "未注册动作查询按默认值降级");
                Assert.AreEqual(Vector2.zero, handler.GetVector2(UNREGISTERED_ACTION));
                ((IServiceLifecycle)handler).Destroy();
            });
        }
    }
}
#endif
