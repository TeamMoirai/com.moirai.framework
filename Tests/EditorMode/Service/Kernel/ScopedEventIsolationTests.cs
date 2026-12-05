using Moirai.Atropos;
using NUnit.Framework;

namespace Service.Kernel
{
    /// <summary>
    /// 作用域订阅台账实例级化验收（方案 W7.7/W7.9.4）：两个世界各自作用域订阅互不干扰；世界销毁只清理本世界订阅；未作用域订阅仍走进程级通道。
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
                Assert.AreEqual(1, aReceived, "前提：两个世界的订阅都在派发");
                Assert.AreEqual(1, bReceived, "前提：两个世界的订阅都在派发");

                worldA.ShutdownScope(EServiceScopeKind.Scene);

                EventBus.Publish(new Ping());
                Assert.AreEqual(1, aReceived, "A 关停 Scene 只清理 A 自己的登记");
                Assert.AreEqual(2, bReceived, "B 的订阅不受 A 关停影响（实例级台账，W7.7）");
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

        [Test]
        public void UnscopedSubscription_SurvivesWorldTeardown()
        {
            var received = 0;
            EventBus.Subscribe<Ping>((in Ping _) => received++);

            using (var world = new ServiceWorld())
            {
                EventBus.SubscribeScoped<Ping>(world, EServiceScopeKind.Scene, (in Ping _) => { });
                world.Dispose();
            }

            EventBus.Publish(new Ping());
            Assert.AreEqual(1, received, "未作用域订阅仍走进程级通道，不随世界销毁清理（W7.7 口径）");
        }
    }
}
