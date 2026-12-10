using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Debugger;
using NUnit.Framework;
using Testing;

namespace Service.Kernel
{
    /// <summary>
    /// 轮询 0-GC 审计：每个可直驱的轮询服务与容器分发，预热后连续 600 次空闲轮询不得产生托管分配。
    /// </summary>
    /// <remarks>
    /// 处理器脱离容器直驱，发布出口以玩家侧报告为准；构造不了的登记 <see cref="s_WorldBound"/>，未登记即判红。
    /// </remarks>
    [TestFixture]
    [Category("Performance")]
    public sealed class ServiceTickAllocationTests
    {
        private const int MEASURED_POLLS = 600;
        private const float STEP_SECONDS = 1f / 60f;

        /// <summary>构造依赖外部世界的轮询服务：类型名 → 原因。</summary>
        private static readonly Dictionary<string, string> s_WorldBound = new Dictionary<string, string>
        {
            { "DefaultUIBackend", "构造需要后端工厂集合与宿主装配（无无参构造），脱容器直驱会改变语义" },
        };

        public static IEnumerable<TestCaseData> Sources()
        {
            foreach (Type type in TickableTypes())
            {
                yield return new TestCaseData(type);
            }
        }

        [Test]
        public void KnownAllocation_AnyRuntime_IsDetected()
        {
            AllocationCapture.CalibrateKnownAllocation();
        }

        [Test]
        public void WorldBound_EachEntry_MatchesATickable()
        {
            foreach (string name in s_WorldBound.Keys)
            {
                bool found = false;
                foreach (Type type in TickableTypes())
                {
                    found |= type.Name == name;
                }

                Assert.IsTrue(found, "排除清单里的 " + name + " 已不是轮询服务，应删除该条");
            }
        }

        [TestCaseSource(nameof(Sources))]
        public void IdlePoll_AfterWarmup_AllocatesZeroBytes(Type handlerType)
        {
            if (s_WorldBound.TryGetValue(handlerType.Name, out string reason))
            {
                Assert.Ignore(handlerType.Name + "：" + reason);
            }

            var tickable = (IServiceTickable)Activator.CreateInstance(handlerType, true);
            // 调试器激活后首帧会建 IMGUI 宿主对象，关窗只量日志捕获排空
            if (tickable is DefaultDebuggerBackend debugger)
            {
                debugger.Internal_ActiveWindowTypeOverride = DebuggerActiveWindowType.AlwaysClose;
            }

            ((IServiceLifecycle)tickable).Initialize();
            try
            {
                MeasureIdle(handlerType.Name + ".Tick", () => tickable.Tick(STEP_SECONDS, STEP_SECONDS));
                if (tickable is IServiceFixedTickable fixedTickable)
                {
                    MeasureIdle(handlerType.Name + ".FixedTick", () => fixedTickable.FixedTick(STEP_SECONDS, STEP_SECONDS));
                }

                if (tickable is IServiceLateTickable lateTickable)
                {
                    MeasureIdle(handlerType.Name + ".LateTick", () => lateTickable.LateTick(STEP_SECONDS, STEP_SECONDS));
                }
            }
            finally
            {
                ((IServiceLifecycle)tickable).Destroy();
            }
        }

        [Test]
        public void Dispatch_RegisteredServices_AllocatesZeroBytes()
        {
            var tickOnly = new TickProbe();
            var allPhase = new AllPhaseProbe();
            using (var world = new ServiceWorld())
            {
                world.Register(EServiceScopeKind.App, typeof(ITickProbe), tickOnly);
                world.Register(EServiceScopeKind.App, typeof(IAllPhaseProbe), allPhase);
                world.Initialize();

                MeasureIdle("ServiceWorld.Tick", () => world.Tick(STEP_SECONDS, STEP_SECONDS));
                MeasureIdle("ServiceWorld.FixedTick", () => world.FixedTick(STEP_SECONDS, STEP_SECONDS));
                MeasureIdle("ServiceWorld.LateTick", () => world.LateTick(STEP_SECONDS, STEP_SECONDS));
            }

            Assert.AreEqual(MEASURED_POLLS + 1, tickOnly.Polls, "分发应每次都走到 Tick 探针");
            Assert.AreEqual((MEASURED_POLLS + 1) * 3, allPhase.Polls, "分发应每次都走到三类轮询探针");
        }

        private static IEnumerable<Type> TickableTypes()
        {
            foreach (Type type in typeof(GameServices).Assembly.GetTypes())
            {
                if (!type.IsAbstract && typeof(IServiceTickable).IsAssignableFrom(type))
                {
                    yield return type;
                }
            }
        }

        private static void MeasureIdle(string name, Action poll)
        {
            AllocationCapture.MeasureManaged("idle-" + name, MEASURED_POLLS, poll,
                allocs => Assert.AreEqual(0, allocs, name + " 空闲轮询不得产生托管分配"));
        }

        private interface ITickProbe : IService
        {
        }

        private interface IAllPhaseProbe : IService
        {
        }

        /// <summary>
        /// 只计数的探针：证明分发确实走到了服务。
        /// </summary>
        private sealed class TickProbe : ServiceBase, ITickProbe, IServiceTickable
        {
            public int Polls;

            public void Tick(float elapseSeconds, float realElapseSeconds) => Polls++;
        }

        private sealed class AllPhaseProbe : ServiceBase, IAllPhaseProbe, IServiceTickable, IServiceFixedTickable, IServiceLateTickable
        {
            public int Polls;

            public void Tick(float elapseSeconds, float realElapseSeconds) => Polls++;

            public void FixedTick(float elapseSeconds, float realElapseSeconds) => Polls++;

            public void LateTick(float elapseSeconds, float realElapseSeconds) => Polls++;
        }
    }
}
