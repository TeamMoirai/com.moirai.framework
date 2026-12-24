using System;
using Moirai.Atropos;
using Moirai.Atropos.Tasks;
using NUnit.Framework;
using Testing;

namespace Service.Kernel
{
    /// <summary>
    /// 任务完成派发 0-GC：OnTaskComplete 取监听器快照不得逐次分配（ListPool 复用）。
    /// </summary>
    /// <remarks>
    /// 发布点直接构造 <see cref="TaskCompleteEventMessage"/> 指向池化任务的完成事件，不经 PostComplete 释放，
    /// 使同一事件可重复派发；每轮重新登记先决条件以恢复快照内容。
    /// 分配观测走 GC.Alloc 采样事件数，测量窗预热由 <see cref="AllocationCapture.MeasureManaged"/> 承担。
    /// </remarks>
    [TestFixture]
    public sealed class TaskCompletionAllocationTests
    {
        private sealed class ProbeTask : PooledTaskBase<ProbeTask>
        {
        }

        [Test]
        public void OnTaskComplete_AfterWarmup_AllocatesZeroBytes()
        {
            ProbeTask owner = ProbeTask.GetPooled();
            ProbeTask listener = ProbeTask.GetPooled();
            // GetPooled 返回引用计数为 0；持有方必须显式 Acquire 配对交还 Dispose
            owner.Acquire();
            listener.Acquire();
            TaskCompleteEvent evt = owner.GetCompleteEvent();
            Action cycle = () =>
            {
                evt.Listeners.Clear();
                listener.RegisterPrerequisite(owner);
                EventBus.Publish(new TaskCompleteEventMessage(evt));
            };

            evt.Listeners.Clear();
            listener.RegisterPrerequisite(owner);
            Assert.AreEqual(1, evt.Listeners.Count, "前提：完成事件须带监听器，否则 0 分配可能是空操作假绿");

            try
            {
                AllocationCapture.MeasureManaged("task-complete-dispatch", 10_000, cycle,
                    allocs => Assert.AreEqual(0, allocs, "任务完成派发快照必须零分配"));
            }
            finally
            {
                listener.UnregisterPrerequisite(owner);
                owner.Dispose();
                listener.Dispose();
            }
        }
    }
}
