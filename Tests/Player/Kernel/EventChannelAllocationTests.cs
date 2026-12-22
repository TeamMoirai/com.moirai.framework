using System;
using Moirai.Atropos;
using NUnit.Framework;
using Testing;

namespace Service.Kernel
{
    /// <summary>
    /// 事件热路径 0-GC：稳态发布、订阅退订均不得产生托管分配。
    /// </summary>
    /// <remarks>
    /// 回调与发布动作都是缓存的静态字段——C# 9 不缓存方法组转换，裸写每次都会分配一个委托。 <br />
    /// 分配观测走 <c>GC.Alloc</c> 采样事件数，发布出口以玩家侧报告为准。
    /// </remarks>
    [TestFixture]
    [Category("Performance")]
    public sealed class EventChannelAllocationTests
    {
        private static int s_Received;

        private struct Ping : IGameEvent
        {
            public int Value;
        }

        private static void OnPing(in Ping evt) => s_Received += evt.Value;

        private static readonly EventDelegate<Ping> s_OnPing = OnPing;
        private static readonly Action s_Publish = () => EventBus.Publish(new Ping { Value = 1 });

        [Test]
        public void Publish_AfterWarmup_AllocatesZeroBytes()
        {
            EventBus.Subscribe(s_OnPing);
            try
            {
                // 预热：jit 与快照数组扩容收敛
                for (int i = 0; i < 64; i++) s_Publish();

                // 先证明操作真实发生（订阅确实派发到回调），再测分配——否则 0 分配可能是空操作假绿。
                // 派发计数自证（精确 10000），不借 MeasureManaged：它的契约含一次预热调用，计数会差一。
                int before = s_Received;
                for (int i = 0; i < 10_000; i++) s_Publish();
                Assert.AreEqual(10_000, s_Received - before, "测量窗内每次发布都必须真实派发到订阅者");

                AllocationCapture.MeasureManaged("event-publish", 10_000, s_Publish,
                    allocs => Assert.AreEqual(0, allocs, "单订阅稳态发布不得产生托管分配"));
            }
            finally
            {
                EventBus.Unsubscribe(s_OnPing);
            }
        }

        [Test]
        public void SubscribeUnsubscribe_AfterWarmup_AllocatesZeroBytes()
        {
            Action cycle = () => { EventBus.Subscribe(s_OnPing); EventBus.Unsubscribe(s_OnPing); };
            for (int i = 0; i < 64; i++) cycle();

            AllocationCapture.MeasureManaged("event-subscribe-unsubscribe", 10_000, cycle,
                allocs => Assert.AreEqual(0, allocs, "订阅退订不得产生托管分配"));

            // 成对操作不得残留订阅：发一次事件，接收计数不应变化
            int before = s_Received;
            EventBus.Publish(new Ping { Value = 1 });
            Assert.AreEqual(before, s_Received, "订阅/退订必须成对，不得残留订阅");
        }

        [Test]
        public void SubscribeWithHandle_Unsubscribe_AfterWarmup_AllocatesZeroBytes()
        {
            Action cycle = () =>
            {
                SubscriptionHandle handle = EventBus.SubscribeWithHandle(s_OnPing);
                handle.Unsubscribe();
            };
            for (int i = 0; i < 64; i++) cycle();

            AllocationCapture.MeasureManaged("event-subscribe-handle", 10_000, cycle,
                allocs => Assert.AreEqual(0, allocs, "句柄订阅/退订不得产生托管分配"));

            int before = s_Received;
            EventBus.Publish(new Ping { Value = 1 });
            Assert.AreEqual(before, s_Received, "句柄退订后不得残留订阅");
        }
    }
}
