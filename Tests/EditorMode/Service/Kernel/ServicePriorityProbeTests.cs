using System.Collections.Generic;
using Moirai.Atropos;
using NUnit.Framework;

namespace Service.Kernel
{
    /// <summary>
    /// 轮询优先级探针：同优先级服务不保证顺序（禁止隐式顺序依赖）；差值服务顺序确定（Priority 大者先轮询）；业务带先于内置带。
    /// </summary>
    /// <remarks>
    /// 经隔离 <see cref="ServiceWorld"/> 驱动（业务测试桩沙盒，不依赖内置服务）； <br />
    /// 同帧顺序记录进静态列表（桩自身无状态）；断言只钉「顺序确定」的场景，同优先级场景只钉「都被执行」—— <br />
    /// 钉住同优先级顺序反而会固化隐式契约（<c>List.Sort</c> 不稳定，顺序不保证）。
    /// </remarks>
    public class ServicePriorityProbeTests
    {
        private interface IProbeContractHigh : IService
        {
        }

        private interface IProbeContractMidA : IService
        {
        }

        private interface IProbeContractMidB : IService
        {
        }

        private interface IProbeContractBusiness : IService
        {
        }

        /// <summary>同帧 Tick 顺序记录（静态；SetUp 清空防串扰）。</summary>
        private static readonly List<string> s_TickOrder = new List<string>();

        private abstract class ProbeBase : ServiceBase, IServiceTickable
        {
            public int TickCount;
            public abstract string ProbeName { get; }

            public void Tick(float elapseSeconds, float realElapseSeconds)
            {
                TickCount++;
                s_TickOrder.Add(ProbeName);
            }
        }

        /// <summary>
        /// 比 MID_TIER 高 100 的探针（显式差值下先轮询）。
        /// </summary>
        private sealed class ProbeHigh : ProbeBase, IProbeContractHigh
        {
            public override int Priority => ServicePriorityOrder.MID_TIER + 100;
            public override string ProbeName => "high";
        }

        /// <summary>
        /// MID_TIER 探针 A（同优先级组）。
        /// </summary>
        private sealed class ProbeMidA : ProbeBase, IProbeContractMidA
        {
            public override int Priority => ServicePriorityOrder.MID_TIER;
            public override string ProbeName => "midA";
        }

        /// <summary>
        /// MID_TIER 探针 B（同优先级组）。
        /// </summary>
        private sealed class ProbeMidB : ProbeBase, IProbeContractMidB
        {
            public override int Priority => ServicePriorityOrder.MID_TIER;
            public override string ProbeName => "midB";
        }

        /// <summary>
        /// 业务带探针（默认 0，先于内置带）。
        /// </summary>
        private sealed class ProbeBusiness : ProbeBase, IProbeContractBusiness
        {
            public override int Priority => 0;
            public override string ProbeName => "business";
        }

        [SetUp]
        public void SetUp() => s_TickOrder.Clear();

        [Test]
        public void ExplicitGap_OrderIsDeterministic_HigherPriorityTicksFirst()
        {
            var high = new ProbeHigh();
            var mid = new ProbeMidA();

            using (var world = new ServiceWorld())
            {
                world.Register(EServiceScopeKind.App, typeof(IProbeContractHigh), high);
                world.Register(EServiceScopeKind.App, typeof(IProbeContractMidA), mid);
                world.Initialize();
                world.Tick(0.016f, 0.016f);
            }

            CollectionAssert.AreEqual(new[] { "high", "midA" }, s_TickOrder,
                "差值 ≥100 的服务对顺序确定：Priority 大者先轮询（显式差值口径）");
            Assert.AreEqual(1, high.TickCount);
            Assert.AreEqual(1, mid.TickCount);
        }

        [Test]
        public void SamePriority_BothTick_EveryFrame_OrderNotAsserted()
        {
            var a = new ProbeMidA();
            var b = new ProbeMidB();

            using (var world = new ServiceWorld())
            {
                world.Register(EServiceScopeKind.App, typeof(IProbeContractMidA), a);
                world.Register(EServiceScopeKind.App, typeof(IProbeContractMidB), b);
                world.Initialize();
                world.Tick(0.016f, 0.016f);
                world.Tick(0.016f, 0.016f);
            }

            Assert.AreEqual(2, a.TickCount, "同优先级探针每帧都被轮询（不因优先级同值而丢失 Tick）");
            Assert.AreEqual(2, b.TickCount, "同优先级探针每帧都被轮询（不因优先级同值而丢失 Tick）");
            Assert.AreEqual(4, s_TickOrder.Count);
            // 不断言 A/B 相对顺序：List.Sort 不稳定，同值顺序不构成契约（禁止隐式顺序依赖）
        }

        [Test]
        public void BusinessBand_TicksBeforeBuiltinBand()
        {
            var business = new ProbeBusiness();
            var mid = new ProbeMidA();

            using (var world = new ServiceWorld())
            {
                world.Register(EServiceScopeKind.App, typeof(IProbeContractBusiness), business);
                world.Register(EServiceScopeKind.App, typeof(IProbeContractMidA), mid);
                world.Initialize();
                world.Tick(0.016f, 0.016f);
            }

            CollectionAssert.AreEqual(new[] { "business", "midA" }, s_TickOrder,
                "业务服务（默认 0）先于内置中层带（-1005）轮询——输入采样等业务前置依赖的分带保证");
        }
    }
}
