using System;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using NUnit.Framework;
using UnityEngine;

namespace Service.Asset
{
    /// <summary>
    /// packed key 三条名称轴的共享注册表实现的行为契约。
    /// </summary>
    /// <remarks>
    /// 三条名称轴共用同一份实现，其中两处同形异义的分岔必须逐个对齐。
    /// </remarks>
    public sealed class AssetNameRegistryTests
    {
        private const int Max = 8;

        [Test]
        public void GetOrAdd_Deduplicates_AndIsStablePerValue()
        {
            var registry = new AssetNameRegistry<string>(Max, string.Empty);

            int a = registry.GetOrAdd("alpha");
            int b = registry.GetOrAdd("beta");
            Assert.AreNotEqual(a, b);
            Assert.AreEqual(a, registry.GetOrAdd("alpha"), "同名必须回同一个 id，否则同一条资源会编出两个键");
        }

        [Test]
        public void TryGetId_DoesNotIntern()
        {
            var registry = new AssetNameRegistry<string>(Max, string.Empty);
            registry.GetOrAdd("known");

            Assert.IsTrue(registry.TryGetId("known", out int knownId));
            Assert.IsFalse(registry.TryGetId("unknown", out _),
                "非驻留取键路径不得登记新 id——它会顺手撑大 id 空间");


            // 关键判据：三次落空不该烧掉任何 id——若 TryGetId 顺手登记，
            // 之后第一次 GetOrAdd 拿到的就不是 1 号了。
            registry.TryGetId("ghost-1", out _);
            registry.TryGetId("ghost-2", out _);
            registry.TryGetId("ghost-3", out _);
            Assert.AreEqual(2, registry.GetOrAdd("fresh"),
                "非驻留查询不得占用 id：位宽有限，烧掉的 id 会让键空间提前耗尽");
        }

        [Test]
        public void ExceedingAxisWidth_Throws_InsteadOfTruncating()
        {
            var registry = new AssetNameRegistry<string>(Max, string.Empty);
            for (int i = 0; i < Max; i++)
            {
                registry.GetOrAdd("name-" + i);
            }

            Assert.Throws<GameException>(() => registry.GetOrAdd("one-too-many"),
                "超出该轴位宽必须抛：截断会让两条资源编出同一个键");
        }

    }
}
