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
        }
    }
}
