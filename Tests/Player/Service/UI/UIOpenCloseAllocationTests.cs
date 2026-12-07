using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;

namespace Moirai.Atropos.UI.Tests.Player
{
    /// <summary>
    /// 玩家侧开/关窗稳态 0GC 基准：IL2CPP 真机口径的分配证据。
    /// </summary>
    /// <remarks>
    /// 量具口径为 <c>GC.Alloc</c> 采样事件数（官方唯一分配观测通道）；量具先经已知分配校准，采样失效默认判红阻断门禁（详见 <see cref="AllocationCapture"/>）。 <br />
    /// 稳态窗口登记为永久停放档（CacheTimeToDestroy=-1）：关窗保留窗口与视图实例，重开走零装载复用路径。 <br />
    /// 服务与登记在测量窗外完成（构造与登记的分配属于"首次装载允许的有界分配"）。
    /// </remarks>
    public sealed class UIOpenCloseAllocationTests
    {
        /// <summary>被测服务（测量窗外构造）。</summary>
        private DefaultUIHandler _service;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            UIWindowRegistry.ResetForTests();
            UIWindowRegistry.Register(typeof(SteadyProbeWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 10, -1f),
                () => new SteadyProbeWindow());
            _service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
        }

        [Test]
        public void MeasureManaged_能捕获已知分配()
        {
            AllocationCapture.CalibrateKnownAllocation();
        }

        [Test]
        public void OpenCloseRound_SteadyStateAllocatesZero()
        {
            RequirePlayerDomain();
            var events = AllocationCapture.MeasureManaged("ui-open-close", 32, () =>
            {
                _service.OpenAsync<SteadyProbeWindow, EmptyArgs>("probe", default)
                    .GetAwaiter().GetResult();
                _service.CloseAsync(_service.GetWindow("probe").Handle)
                    .GetAwaiter().GetResult();
            }, null);

            Assert.AreEqual(0, events);
        }

        [Test]
        public void ParkedReopenRound_SteadyStateAllocatesZero()
        {
            RequirePlayerDomain();
            // 预热：首次开窗装载后停放，后续走零装载复用。
            _service.OpenAsync<SteadyProbeWindow, EmptyArgs>("probe", default).GetAwaiter().GetResult();
            _service.CloseAsync(_service.GetWindow("probe").Handle).GetAwaiter().GetResult();

            var events = AllocationCapture.MeasureManaged("ui-parked-reopen", 32, () =>
            {
                _service.OpenAsync<SteadyProbeWindow, EmptyArgs>("probe", default)
                    .GetAwaiter().GetResult();
                _service.CloseAsync(_service.GetWindow("probe").Handle)
                    .GetAwaiter().GetResult();
            }, null);

            Assert.AreEqual(0, events, "停放重开必须零装载零分配事件。");
        }

        [Test]
        public void NavigationPushBackRound_WithinEventBudget()
        {
            RequirePlayerDomain();
            const int iterations = 16;

            AllocationCapture.MeasureManaged("ui-navigation", iterations, () =>
            {
                _service.Navigation.PushAsync<SteadyProbeWindow, EmptyArgs>(default)
                    .GetAwaiter().GetResult();
                _service.Navigation.BackAsync().GetAwaiter().GetResult();
            }, allocs => Assert.LessOrEqual(allocs, iterations * 4,
                "导航往返每轮分配事件不得超过 4 次（历史项与结果装箱的有界预算）。"));
        }

        /// <summary>
        /// 「稳态 0 事件」是 IL2CPP Player 口径：编辑器 Mono 域的解释器/JIT 开销必然产出分配事件，
        /// 断言在该域恒红。权威出口是 L3 Run all in Player，编辑器域跑数时显式跳过（有意分流，非掩盖失败）。
        /// </summary>
        private static void RequirePlayerDomain()
        {
            if (UnityEngine.Application.isEditor)
            {
                Assert.Ignore("IL2CPP Player 口径断言：编辑器 Mono 域不跑，权威出口为 L3 Run all in Player。");
            }
        }

        /// <summary>
        /// 稳态探针窗口（永久停放档）。
        /// </summary>
        private sealed class SteadyProbeWindow : UIWindow
        {
        }

        /// <summary>
        /// 空参数占位。
        /// </summary>
        private readonly struct EmptyArgs
        {
        }
    }
}
