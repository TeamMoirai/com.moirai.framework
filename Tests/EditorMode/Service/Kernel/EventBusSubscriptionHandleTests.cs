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
            int residentDuringDispatch = -1;
            EventBus.Subscribe<Ping>((in Ping _) => residentDuringDispatch = EventChannel<Ping>.Instance.SnapshotResidentCount);

            var handlers = new EventDelegate<Ping>[count];
            for (int i = 0; i < count; i++)
            {
                handlers[i] = CreateCapturedHandler();
                EventBus.Subscribe(handlers[i]);
            }

            EventBus.Publish(new Ping());
            Assert.AreEqual(count + 1, residentDuringDispatch, "派发期间快照应持有全部订阅委托");

            // 退订前四个（从头部 RemoveAt 会搬移 _handlers，快照前段同样可能残留旧槽位）
            for (int i = 0; i < count - 1; i++)
            {
                EventBus.Unsubscribe(handlers[i]);
                handlers[i] = null; // 清除测试自身的委托强引用
            }

            Assert.AreEqual(2, EventChannel<Ping>.Instance.SubscriberCount, "退订后应只剩探针与最后一个订阅");
            Assert.AreEqual(0, EventChannel<Ping>.Instance.SnapshotResidentCount,
                "退订后快照不得残留任何旧委托（残留会强引用已退订回调及其捕获对象）");
        }

        [Test]
        public void ScopedUnsubscribe_ClearsSnapshotTail_ReleasesCapturedTarget()
        {
            int residentDuringDispatch = -1;
            EventBus.Subscribe<Ping>((in Ping _) => residentDuringDispatch = EventChannel<Ping>.Instance.SnapshotResidentCount);

            EventDelegate<Ping> handler = CreateCapturedHandler();
            EventBus.SubscribeScoped<Ping>(EServiceScopeKind.Scene, handler);
            handler = null; // 清除测试自身的委托强引用

            EventBus.Publish(new Ping());
            Assert.AreEqual(2, residentDuringDispatch, "派发期间快照应持有探针与作用域订阅委托");

            GameServices.Default.ShutdownScope(EServiceScopeKind.Scene);
            Assert.AreEqual(1, EventChannel<Ping>.Instance.SubscriberCount, "作用域关停后应只剩探针订阅");
            Assert.AreEqual(0, EventChannel<Ping>.Instance.SnapshotResidentCount,
                "按 ID 退订后快照不得残留旧委托（残留会强引用已退订目标）");
        }

        [Test]
        public void ResetStatics_ClearsSnapshotTail_ReleasesCapturedTarget()
        {
            int residentDuringDispatch = -1;
            EventBus.Subscribe<Ping>((in Ping _) => residentDuringDispatch = EventChannel<Ping>.Instance.SnapshotResidentCount);

            EventDelegate<Ping> handler = CreateCapturedHandler();
            EventBus.Subscribe(handler);
            handler = null;

            EventBus.Publish(new Ping());
            Assert.AreEqual(2, residentDuringDispatch, "派发期间快照应持有探针与订阅委托");

            EventBus.ResetStaticsForPlayModeReset();
            Assert.AreEqual(0, EventChannel<Ping>.Instance.SubscriberCount, "清空后订阅数应为 0");
            Assert.AreEqual(0, EventChannel<Ping>.Instance.SnapshotResidentCount,
                "Clear/关 DR 重置不得在快照中留下残留委托引用");
        }

        /// <summary>
        /// 构造捕获实例方法的委托（不订阅）：订阅方式由各用例自行决定。
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static EventDelegate<Ping> CreateCapturedHandler()
        {
            return new CapturedTarget().OnEvent;
        }
    }
}
