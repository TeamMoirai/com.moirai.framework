using System;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace Moirai.Atropos.Tests.EditorMode.Service.Kernel
{
    /// <summary>
    /// EventBus 句柄订阅入口：订阅返回 <see cref="SubscriptionHandle"/>，可查询有效性、退订幂等、陈旧句柄不误删后续订阅；
    /// 同时守护静态通道快照尾部的驻留引用释放。
    /// </summary>
    public sealed class EventBusSubscriptionHandleTests
    {
        private struct Ping : IGameEvent { public int Value; }

        private sealed class CapturedTarget
        {
            public int Value;
            public void OnEvent(in Ping evt) => Value++;
        }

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

        [Test]
        public void Unsubscribe_ClearsSnapshotTail_ReleasesCapturedTargets()
        {
            const int count = 5;
            var weaks = new WeakReference[count];
            var handlers = new EventDelegate<Ping>[count];
            for (int i = 0; i < count; i++)
            {
                (weaks[i], handlers[i]) = SubscribeCaptured();
            }

            // 发布一次把全部委托拷入 _snapshot，构造“订阅收缩后尾部残留”的真实条件
            EventBus.Publish(new Ping());
            Assert.IsTrue(weaks[count - 1].IsAlive, "仍订阅的目标应保持存活");

            for (int i = 0; i < count - 1; i++)
            {
                EventBus.Unsubscribe(handlers[i]);
                handlers[i] = null; // 清除测试自身的委托强引用
            }

            CollectGarbage();
            for (int i = 0; i < count - 1; i++)
            {
                Assert.IsFalse(weaks[i].IsAlive, $"退订后快照尾部不得强引用已退订目标 #{i}");
            }
            Assert.IsTrue(weaks[count - 1].IsAlive, "最后一个仍在订阅的目标应继续存活");
        }

        [Test]
        public void ScopedUnsubscribe_ClearsSnapshotTail_ReleasesCapturedTarget()
        {
            var (weak, handler) = SubscribeCaptured();
            EventBus.SubscribeScoped<Ping>(EServiceScopeKind.Scene, handler);
            handler = null; // 清除测试自身的委托强引用

            EventBus.Publish(new Ping());
            Assert.IsTrue(weak.IsAlive, "作用域关停前目标应保持存活");

            GameServices.Default.ShutdownScope(EServiceScopeKind.Scene);
            CollectGarbage();
            Assert.IsFalse(weak.IsAlive, "按 ID 退订后快照尾部不得强引用已退订目标");
        }

        [Test]
        public void ResetStatics_ClearsSnapshotTail_ReleasesCapturedTarget()
        {
            var (weak, handler) = SubscribeCaptured();
            handler = null;

            EventBus.Publish(new Ping());
            Assert.IsTrue(weak.IsAlive);

            EventBus.ResetStaticsForPlayModeReset();
            CollectGarbage();
            Assert.IsFalse(weak.IsAlive, "Clear/关 DR 重置不得在快照尾部留下强引用");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static (WeakReference Weak, EventDelegate<Ping> Handler) SubscribeCaptured()
        {
            var target = new CapturedTarget();
            EventDelegate<Ping> handler = target.OnEvent;
            EventBus.Subscribe(handler);
            return (new WeakReference(target), handler);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CollectGarbage()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }
}
