using NUnit.Framework;

namespace Moirai.Atropos.Tests.EditorMode.Service.Kernel
{
    /// <summary>
    /// EventBus 句柄订阅入口：订阅返回 <see cref="SubscriptionHandle"/>，可查询有效性、退订幂等、陈旧句柄不误删后续订阅。
    /// </summary>
    public sealed class EventBusSubscriptionHandleTests
    {
        private struct Ping : IGameEvent { public int Value; }

        [SetUp]
        public void SetUp()
        {
            EventBus.ResetStaticsForPlayModeReset();
            GameServices.Shutdown();
        }

        [Test]
        public void SubscribeWithHandle_Unsubscribe_StopsDelivery()
        {
            int count = 0;
            SubscriptionHandle handle = EventBus.SubscribeWithHandle<Ping>((in Ping _) => count++);

            Assert.IsTrue(handle.IsValid);
            EventBus.Publish(new Ping { Value = 1 });
            Assert.AreEqual(1, count);

            Assert.IsTrue(handle.Unsubscribe());
            Assert.IsFalse(handle.IsValid);

            EventBus.Publish(new Ping { Value = 2 });
            Assert.AreEqual(1, count, "退订后不应再收到事件");
        }

        [Test]
        public void StaleHandle_DoesNotRemoveLaterSubscription()
        {
            int first = 0;
            int second = 0;
            SubscriptionHandle firstHandle = EventBus.SubscribeWithHandle<Ping>((in Ping _) => first++);
            Assert.IsTrue(firstHandle.Unsubscribe());

            SubscriptionHandle secondHandle = EventBus.SubscribeWithHandle<Ping>((in Ping _) => second++);
            Assert.IsFalse(firstHandle.Unsubscribe(), "陈旧句柄不得误删后续订阅");

            EventBus.Publish(new Ping());
            Assert.AreEqual(0, first);
            Assert.AreEqual(1, second);
            Assert.IsTrue(secondHandle.IsValid);
        }

        [Test]
        public void UnsubscribeDuringPublish_InvalidatesHandleImmediately_AndTakesEffectAfterDispatch()
        {
            int selfCount = 0;
            int otherCount = 0;
            SubscriptionHandle handle = default;

            handle = EventBus.SubscribeWithHandle<Ping>((in Ping _) =>
            {
                selfCount++;
                handle.Unsubscribe();
            });
            EventBus.Subscribe<Ping>((in Ping _) => otherCount++);

            EventBus.Publish(new Ping());

            Assert.AreEqual(1, selfCount);
            Assert.AreEqual(1, otherCount, "发布期退订排队，本轮仍派发其他订阅者");
            Assert.IsFalse(handle.IsValid, "发布期退订应立即视为失效");

            EventBus.Publish(new Ping());
            Assert.AreEqual(1, selfCount, "下一次发布不应再派发给已退订的订阅者");
            Assert.AreEqual(2, otherCount);
        }
    }
}
