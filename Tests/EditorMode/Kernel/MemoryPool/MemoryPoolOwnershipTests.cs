using System;
using System.Collections.Generic;
using System.Threading;
using Moirai.Atropos;
using NUnit.Framework;
using Mp = Moirai.Atropos.MemoryPool;

namespace Kernel.MemoryPool
{
    /// <summary>
    /// 归属与生命周期契约：谁借的谁还、还得掉的才还、坏回调不能改账，以及跨池、跨线程与突发溢出这些账本边界。
    /// </summary>
    public sealed class MemoryPoolOwnershipTests : MemoryPoolFixture
    {
        [Test]
        public void ReturnClearsPayloadAndReusesIdentity()
        {
            PoolItem item = MemoryPool<PoolItem>.Acquire();
            item.Payload = new object();
            MemoryPool<PoolItem>.Release(item);

            Assert.IsNull(item.Payload);
            Assert.AreEqual(1, item.Clears);
            Assert.AreSame(item, MemoryPool<PoolItem>.Acquire(), "归还后没有把同一实例再发出去");
            MemoryPool<PoolItem>.Release(item);
            Assert.AreEqual(0, Info<PoolItem>().UsingCount);
        }





        [TestCase("Acquire")]
        [TestCase("ResetStats")]
        public void SamePoolMutationDuringClearIsRejected(string operation)
        {
            PoolItem item = MemoryPool<PoolItem>.Acquire();
            PoolItem other = MemoryPool<PoolItem>.Acquire();
            Action mutation = operation switch
            {
                "Acquire" => () => MemoryPool<PoolItem>.Acquire(),
                "Release" => () => MemoryPool<PoolItem>.Release(other),
                "Add" => () => MemoryPool<PoolItem>.Add(1),
                "Shrink" => () => MemoryPool<PoolItem>.Shrink(0),
                "Compact" => () => MemoryPool<PoolItem>.Compact(),
                "SetCapacity" => () => MemoryPool<PoolItem>.SetCapacity(4, 4),
                "ClearAll" => () => MemoryPool<PoolItem>.ClearAll(),
                "Trim" => () => MemoryPool<PoolItem>.TrimNativeMetadata(),
                _ => () => MemoryPool<PoolItem>.ResetStats()
            };

            bool rejected = false;
            item.OnClear = () =>
            {
                try
                {
                    mutation();
                }
                catch (InvalidOperationException)
                {
                    rejected = true;
                }
            };
            MemoryPool<PoolItem>.Release(item);
            item.OnClear = null;
            MemoryPool<PoolItem>.Release(other);

            Assert.IsTrue(rejected, $"Clear() 期间 {operation} 未被拒绝");
        }





        [TestCase(31)]
        [TestCase(32)]
        public void BurstOverflowRetiresOnlyReturnedObjects(int count)
        {
            MemoryPool<PoolItem>.SetCapacity(4, 4);
            PoolItem[] items = new PoolItem[count];
            for (int i = 0; i < count; i++)
            {
                items[i] = MemoryPool<PoolItem>.Acquire();
            }

            for (int i = 0; i < count; i++)
            {
                MemoryPool<PoolItem>.Release(items[i]);
            }

            Assert.AreEqual(Math.Min(4, count), Info<PoolItem>().UnusedCount, "硬上限没有收住空闲量");
            Assert.AreEqual(0, Info<PoolItem>().UsingCount);
            int evicted = 0;
            for (int i = 0; i < count; i++)
            {
                evicted += items[i].Evictions;
            }

            Assert.AreEqual(Math.Max(0, count - 4), evicted, "溢出对象被驱逐的只数不对");
        }

    }
}
