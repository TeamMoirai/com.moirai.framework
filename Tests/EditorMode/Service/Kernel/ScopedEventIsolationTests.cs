using Moirai.Atropos;
using NUnit.Framework;

namespace Service.Kernel
{
    /// <summary>
    /// 作用域订阅台账实例级化验收：两个世界各自作用域订阅的退订互不串删；世界销毁只清理本世界订阅；
    /// 事件通道本身为进程全局静态单例，不隔离消息投递；未作用域订阅仍走进程级通道。
    /// </summary>
    public class ScopedEventIsolationTests
    {
        public struct Ping : IGameEvent
        {
        }

        [SetUp]
        public void SetUp() => EventBus.ResetStaticsForPlayModeReset();

        [TearDown]
        public void TearDown() => EventBus.ResetStaticsForPlayModeReset();

        [Test]
        public void TwoWorlds_ScopedSubscriptions_AreIsolated()
        {
            var aReceived = 0;
            var bReceived = 0;

            using (var worldA = new ServiceWorld())
            using (var worldB = new ServiceWorld())
            {
                EventBus.SubscribeScoped<Ping>(worldA, EServiceScopeKind.Scene, (in Ping _) => aReceived++);
                EventBus.SubscribeScoped<Ping>(worldB, EServiceScopeKind.Scene, (in Ping _) => bReceived++);

                EventBus.Publish(new Ping());
                Assert.AreEqual(1, aReceived, "前提：全局通道不隔离消息投递，两个世界的订阅都收到事件");
                Assert.AreEqual(1, bReceived, "前提：全局通道不隔离消息投递，两个世界的订阅都收到事件");

                worldA.ShutdownScope(EServiceScopeKind.Scene);

                EventBus.Publish(new Ping());
                Assert.AreEqual(1, aReceived, "A 关停 Scene 只清理 A 自己的登记");
                Assert.AreEqual(2, bReceived, "B 的订阅不受 A 关停影响（实例级台账）");
            }
        }

        [Test]
        public void WorldDispose_ClearsOnlyOwnScopedSubscriptions()
        {
            var aReceived = 0;
            var bReceived = 0;

            var worldA = new ServiceWorld();
            using (var worldB = new ServiceWorld())
            {
                EventBus.SubscribeScoped<Ping>(worldA, EServiceScopeKind.Gameplay, (in Ping _) => aReceived++);
                EventBus.SubscribeScoped<Ping>(worldB, EServiceScopeKind.Scene, (in Ping _) => bReceived++);

                worldA.Dispose();

                EventBus.Publish(new Ping());
                Assert.AreEqual(0, aReceived, "世界销毁清空本世界全部作用域登记");
                Assert.AreEqual(1, bReceived, "另一世界的订阅不受影响");
            }

            EventBus.Publish(new Ping());
            Assert.AreEqual(1, bReceived, "B 销毁后自身登记也被清理：再次发布不再派发给 B（计数保持而非归零）");
        }

    }
}
