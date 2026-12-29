using System;
using System.Collections.Generic;
using Moirai.Atropos.ObjectPool;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;

namespace Service.ObjectPool
{
    /// <summary>
    /// 共享池维护调度器回归测试：入堆/更新/移除/到期顺序/取消/清空。
    /// </summary>
    /// <remarks>毒项隔离路径的日志数量不可枚举，消噪窗口经 <c>UtfLogExpect.ScopedIgnore()</c> 打开。</remarks>
    public sealed class PoolMaintenanceSchedulerTests
    {
        #region 测试桩 [TEST FAKES]

        private sealed class FakeItem : IPoolMaintenanceItem
        {
            public int MaintenanceHeapIndex { get; set; } = -1;

            public List<(float now, bool lowMemory)> Executions { get; } = new List<(float, bool)>();

            public void ExecuteMaintenance(float now, bool lowMemory)
            {
                Executions.Add((now, lowMemory));
            }
        }

        private sealed class ThrowingItem : IPoolMaintenanceItem
        {
            public int MaintenanceHeapIndex { get; set; } = -1;

            public int ExecutionCount { get; private set; }

            public void ExecuteMaintenance(float now, bool lowMemory)
            {
                ExecutionCount++;
                throw new InvalidOperationException("maintenance boom");
            }
        }

        private sealed class ImmediateRescheduleItem : IPoolMaintenanceItem
        {
            private readonly PoolMaintenanceScheduler _scheduler;

            public ImmediateRescheduleItem(PoolMaintenanceScheduler scheduler)
            {
                _scheduler = scheduler;
            }

            public int MaintenanceHeapIndex { get; set; } = -1;

            public int ExecutionCount { get; private set; }

            public void ExecuteMaintenance(float now, bool lowMemory)
            {
                ExecutionCount++;
                // 模拟 "due <= now" 的立即重排（到期时间设为当前时刻）。
                _scheduler.Schedule(this, now);
            }
        }

        #endregion

        #region 调度 [SCHEDULING]

        [Test]
        public void Schedule_MaxValue_RemovesItem()
        {
            PoolMaintenanceScheduler scheduler = new PoolMaintenanceScheduler();
            FakeItem item = new FakeItem();
            scheduler.Schedule(item, 10f);

            scheduler.Schedule(item, float.MaxValue);

            Assert.AreEqual(0, scheduler.Count);
            Assert.AreEqual(-1, item.MaintenanceHeapIndex);
        }

        #endregion

        #region 到期处理 [PROCESS DUE]

        [Test]
        public void ProcessDue_DueItem_ExecutesWithLowMemoryFalse()
        {
            PoolMaintenanceScheduler scheduler = new PoolMaintenanceScheduler();
            FakeItem item = new FakeItem();
            scheduler.Schedule(item, 10f);

            scheduler.ProcessDue(10f);

            Assert.AreEqual(1, item.Executions.Count);
            Assert.AreEqual(10f, item.Executions[0].now);
            Assert.IsFalse(item.Executions[0].lowMemory);
        }

        [Test]
        public void ProcessDue_ItemReschedulesImmediately_TerminatesBounded()
        {
            PoolMaintenanceScheduler scheduler = new PoolMaintenanceScheduler();
            ImmediateRescheduleItem item = new ImmediateRescheduleItem(scheduler);

            scheduler.Schedule(item, 0f);
            scheduler.ProcessDue(10f);

            // 立即重排（due == now）必须被迭代上界截断（时钟冻结环境亦安全），不得无限循环。
            Assert.AreEqual(1, item.ExecutionCount, "本轮只处理进入本轮时已到期的项，同帧重排不得二次执行");
            Assert.AreEqual(1, scheduler.Count, "item stays scheduled for next frame");
            Assert.AreEqual(0, scheduler.PendingCount, "工作集应在派发完后归零");

            scheduler.ProcessDue(10f);
            Assert.AreEqual(2, item.ExecutionCount, "重排项在下一次调用里续跑");
            Assert.AreEqual(1, scheduler.Count);
        }

        #endregion

        #region 异常隔离 [FAULT ISOLATION]

        [Test]
        public void ProcessDue_PoisonItemThrows_RemainingDueItemsStillExecute()
        {
            PoolMaintenanceScheduler scheduler = new PoolMaintenanceScheduler();
            ThrowingItem poison = new ThrowingItem();
            FakeItem second = new FakeItem();
            FakeItem third = new FakeItem();

            // 毒项排最早，确保它先执行、抛在其余到期项之前。
            scheduler.Schedule(second, 20f);
            scheduler.Schedule(third, 30f);
            scheduler.Schedule(poison, 10f);

            using (UtfLogExpect.ScopedIgnore())
            {
                Assert.DoesNotThrow(() => scheduler.ProcessDue(100f));
                Assert.AreEqual(1, poison.ExecutionCount, "抛出项当场出堆");

                // 必须循环排空，不能断言"一次调用走完本轮"：ProcessDue 有 1ms 墙钟预算，
                // 而抛出那一格的 Fatal（Editor 里连栈一起落日志）单独就可能吃满它，
                // 其余到期项因此被推迟到下一次调用——那是预算的本意，不是隔离失效。
                for (int i = 0; i < 8 && (scheduler.Count > 0 || scheduler.PendingCount > 0); i++)
                {
                    scheduler.ProcessDue(100f);
                }
            }

            Assert.AreEqual(0, scheduler.Count, "due queue must drain");
            Assert.AreEqual(1, poison.ExecutionCount, "dequeued poison must not come back");
            Assert.AreEqual(1, second.Executions.Count, "a poisoned pool must not truncate the due round");
            Assert.AreEqual(1, third.Executions.Count);
        }

        #endregion

    }
}
