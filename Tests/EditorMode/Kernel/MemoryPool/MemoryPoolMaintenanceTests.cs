using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using Mp = Moirai.Atropos.MemoryPool;

namespace Kernel.MemoryPool
{
    /// <summary>
    /// 维护路径回归：预算、水位、页退役与回收、坏回调隔离，以及"全局入口不得从池回调里重入"。
    /// </summary>
    public sealed class MemoryPoolMaintenanceTests : MemoryPoolFixture
    {
        [Test]
        public void RepeatedConstructorFailuresDoNotConsumeSlots()
        {
            InvalidOperationException cause = new InvalidOperationException("constructor");
            ConstructorItem.Construct = () => throw cause;
            for (int i = 0; i < 100; i++)
            {
                Assert.IsTrue(CausedBy(CatchThrows(() => MemoryPool<ConstructorItem>.Acquire()), cause));
            }

            Assert.AreEqual(0, Info<ConstructorItem>().UsingCount, "构造失败累积了租约");
            Assert.AreEqual(0, Info<ConstructorItem>().CreateCount, "构造失败累积了创建数");
            Assert.AreEqual(0, Info<ConstructorItem>().PageCapacity, "构造失败白占了页");

            ConstructorItem.Construct = null;
            ConstructorItem[] items = new ConstructorItem[257];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = MemoryPool<ConstructorItem>.Acquire();
            }

            for (int i = 0; i < items.Length; i++)
            {
                MemoryPool<ConstructorItem>.Release(items[i]);
            }

            Assert.AreEqual(0, Info<ConstructorItem>().UsingCount);
        }




        // 阶段名按字符串传入：枚举本体在 public / internal 之间摇摆过，
        // 而 public 测试方法把类型写进签名会让整套测试程序集随那次改动一起编不过（CS0051）。
        [TestCase("Boot", 32)]
        [TestCase("Gameplay", 2)]
        public void ExplicitAddUsesPhaseBudget(string phaseName, int budget)
        {
            EMemoryPoolPhase phase = (EMemoryPoolPhase)Enum.Parse(typeof(EMemoryPoolPhase), phaseName);
            MemoryPoolRegistry.Phase = phase;
            MemoryPool<PoolItem>.Add(100);
            Assert.AreEqual(budget, Info<PoolItem>().UnusedCount, $"{phase} 阶段单次 Add 建超了预算");

            Tick();
            Assert.AreEqual(budget * 2, Info<PoolItem>().UnusedCount, $"{phase} 阶段后续 Tick 没按同一预算续建");
        }



        [Test]
        public void LowMemoryEvictsWithinBudgetAndPreservesLeases()
        {
            PoolItem[] items = new PoolItem[81];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = MemoryPool<PoolItem>.Acquire();
            }

            for (int i = 0; i < 80; i++)
            {
                MemoryPool<PoolItem>.Release(items[i]);
            }

            MemoryPoolRegistry.Phase = EMemoryPoolPhase.LowMemory;
            Tick();
            Assert.AreEqual(48, Info<PoolItem>().UnusedCount, "低内存首轮没按 32 的驱逐预算剪");
            Assert.AreEqual(1, Info<PoolItem>().UsingCount);

            Tick(2);
            Assert.AreEqual(0, Info<PoolItem>().UnusedCount, "低内存没把空闲储备剪空");
            Assert.AreEqual(0, items[80].Evictions, "在外的对象被驱逐了");

            MemoryPool<PoolItem>.Release(items[80]);
            Tick();
            Assert.AreEqual(0, Info<PoolItem>().UnusedCount, "最后一个归还后又攒出了空闲储备");
        }










    }
}
