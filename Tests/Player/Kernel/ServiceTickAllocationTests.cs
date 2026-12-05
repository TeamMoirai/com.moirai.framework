using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Debugger;
using NUnit.Framework;
using Testing;

namespace Service.Kernel
{
    /// <summary>
    /// 轮询 0-GC 审计（方案 W8.6）：每个可直驱的轮询服务预热后连续 600 次空闲轮询不得产生托管分配。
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
            { "UIService", "Tick 体为空，构造需要后端工厂" },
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
            if (tickable is DefaultDebuggerHandler debugger)
            {
                debugger.Internal_ActiveWindowTypeOverride = DebuggerActiveWindowType.AlwaysClose;
            }

            ((IServiceLifecycle)tickable).Initialize();
            try
            {
                MeasureIdle(handlerType, "Tick", () => tickable.Tick(STEP_SECONDS, STEP_SECONDS));
                if (tickable is IServiceFixedTickable fixedTickable)
                {
                    MeasureIdle(handlerType, "FixedTick", () => fixedTickable.FixedTick(STEP_SECONDS, STEP_SECONDS));
                }

                if (tickable is IServiceLateTickable lateTickable)
                {
                    MeasureIdle(handlerType, "LateTick", () => lateTickable.LateTick(STEP_SECONDS, STEP_SECONDS));
                }
            }
            finally
            {
                ((IServiceLifecycle)tickable).Destroy();
            }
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

        private static void MeasureIdle(Type handlerType, string phase, Action poll)
        {
            AllocationCapture.MeasureManaged("idle-" + phase + "-" + handlerType.Name, MEASURED_POLLS, poll,
                allocs => Assert.AreEqual(0, allocs, handlerType.Name + " 空闲 " + phase + " 不得产生托管分配"));
        }
    }
}
