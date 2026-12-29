using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;

namespace Moirai.Atropos.UI.Tests.Player
{
    /// <summary>
    /// 真实 UGUI 装载路径的开/关窗稳态 0GC 基准：补齐原基准只用 FakeBackend 未覆盖 UGUI 装载的缺口。
    /// </summary>
    /// <remarks>
    /// 首次开窗走真实 UGUI Host/Canvas/Raycaster 装配，分配落在测量窗预热发内；
    /// 窗口登记为永久停放档，关窗后重开走零装载复用路径，稳态断言 0 个 GC.Alloc 事件。
    /// 采样失效默认判红，详见 <see cref="AllocationCapture"/>。
    /// </remarks>
    public sealed class UGUIOpenCloseAllocationTests
    {
        private DefaultUIBackend _service;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            UIWindowRegistry.ResetForTests();
            UIWindowRegistry.Register(typeof(SteadyUGUIWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, -1f),
                () => new SteadyUGUIWindow());

            System.Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> loader =
                (request, ct) => UniTask.FromResult(new GameObject(request.WindowId, typeof(RectTransform)));
            _service = new UIServiceBuilder()
                .WithBackend(new UGUIBackendFactory(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), loader))
                .WithDefaultBackendId(UGUIBackendDescriptor.BACKEND_ID)
                .Build();
        }

        /// <summary>
        /// OpenCloseRound_UGUI稳态零分配
        /// </summary>
        [Test]
        public void OpenCloseRound_UGUI_SteadyStateAllocatesZero()
        {
            RequirePlayerDomain();
            AllocationCapture.CalibrateKnownAllocation();
            var events = AllocationCapture.MeasureManaged("ugui-open-close", 32, () =>
            {
                _service.OpenAsync<SteadyUGUIWindow, EmptyArgs>("ugui-probe", default)
                    .GetAwaiter().GetResult();
                _service.CloseAsync(_service.GetWindow("ugui-probe").Handle)
                    .GetAwaiter().GetResult();
            }, null);

            Assert.AreEqual(0, events, "UGUI 真实装载路径关窗重开的稳态应为 0 个 GC.Alloc 事件。");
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
        private sealed class SteadyUGUIWindow : UIWindow
        {
        }

        private readonly struct EmptyArgs
        {
        }
    }
}
