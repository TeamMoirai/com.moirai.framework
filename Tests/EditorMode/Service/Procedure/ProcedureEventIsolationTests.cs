using System;
using Moirai.Atropos;
using Moirai.Atropos.Procedure;
using NUnit.Framework;

namespace Service.Procedure
{
    /// <summary>
    /// 流程实例事件隔离：两个流程后端各自维护订阅表，切换广播不跨实例串扰；
    /// 关停 A 后 B 的订阅与广播照常工作。
    /// </summary>
    public class ProcedureEventIsolationTests
    {
        private sealed class ProbeA : ProcedureBase
        {
        }

        private sealed class ProbeB : ProcedureBase
        {
        }

        [Test]
        public void ProcedureEvents_AreIsolatedPerBackend_AndShutdownDoesNotAffectOtherWorld()
        {
            var backendA = new DefaultProcedureBackend();
            var backendB = new DefaultProcedureBackend();
            ((IServiceLifecycle)backendA).Initialize();
            ((IServiceLifecycle)backendB).Initialize();

            int countA = 0;
            int countB = 0;
            Action<ProcedureTransitionRecord> onA = _ => countA++;
            Action<ProcedureTransitionRecord> onB = _ => countB++;
            backendA.onProcedureChanged += onA;
            backendB.onProcedureChanged += onB;

            try
            {
                backendA.Initialize(new ProbeA());
                backendB.Initialize(new ProbeA(), new ProbeB());

                backendA.StartProcedure(typeof(ProbeA));
                Assert.AreEqual(1, countA, "A 世界切换应通知 A 的订阅者");
                Assert.AreEqual(0, countB, "A 世界切换不得通知 B 世界的订阅者");

                backendB.StartProcedure(typeof(ProbeA));
                Assert.AreEqual(1, countA, "B 世界切换不得通知 A 世界的订阅者");
                Assert.AreEqual(1, countB, "B 世界切换应通知 B 的订阅者");

                ((IServiceLifecycle)backendA).Destroy();
                backendB.ChangeState(typeof(ProbeB));
                Assert.AreEqual(1, countA, "A 关停后旧订阅者不再接收广播");
                Assert.AreEqual(2, countB, "A 关停不得清空或影响 B 世界的订阅");
            }
            finally
            {
                ((IServiceLifecycle)backendA).Destroy();
                ((IServiceLifecycle)backendB).Destroy();
            }
        }
    }
}
