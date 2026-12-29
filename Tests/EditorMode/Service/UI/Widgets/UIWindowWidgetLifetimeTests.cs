using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.UI.Widgets;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Widgets
{
    /// <summary>
    /// 窗口寿命令牌接线：最终销毁取消、停放不取消，子 Widget 随令牌级联释放。
    /// </summary>
    public sealed class UIWindowWidgetLifetimeTests
    {
        private DefaultUIBackend _service;

        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
            UIRouteRegistry.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            _service?.ShutdownForTests();
            _service = null;
        }

        /// <summary>
        /// 原名：窗口销毁_寿命令牌取消先于OnDestroyed_Widget级联释放
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator WindowDestroyed_LifetimeTokenCancelledBeforeOnDestroyedAndWidgetsCascade() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.Register(typeof(LifetimeProbeWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0f),
                () => new LifetimeProbeWindow());
            _service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
            var open = await _service.OpenAsync<LifetimeProbeWindow, UIEmptyArgs>("lifetime-probe", default);
            Assert.IsTrue(open.IsSuccess);
            var window = (LifetimeProbeWindow)open.Window;
            Assert.IsTrue(window.Token.CanBeCanceled, "开窗后窗口必须持有寿命令牌。");

            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root", null, window.Token);
            var widget = await tree.CreateAsync<ProbeWidget>(
                new UIWidgetLoadRequest("slot", "Assets/Slot.prefab"));

            await _service.CloseAsync(open.WindowHandle);

            Assert.IsTrue(window.Token.IsCancellationRequested, "最终销毁必须取消寿命令牌。");
            Assert.IsTrue(window.TokenCanceledOnDestroyed, "取消必须发生在 OnDestroyed 之前。");
            Assert.IsTrue(tree.IsDisposed, "令牌取消必须级联销毁子树。");
            Assert.AreEqual(1, widget.DisposedCount);
        });

        /// <summary>
        /// 原名：停放关窗_寿命令牌不取消_Widget保留待复用
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator ParkOnClose_LifetimeTokenNotCancelled_WidgetsRetained() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.Register(typeof(LifetimeProbeWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 30f),
                () => new LifetimeProbeWindow());
            _service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
            var open = await _service.OpenAsync<LifetimeProbeWindow, UIEmptyArgs>("lifetime-probe", default);
            var window = (LifetimeProbeWindow)open.Window;
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root", null, window.Token);
            var widget = await tree.CreateAsync<ProbeWidget>(
                new UIWidgetLoadRequest("slot", "Assets/Slot.prefab"));

            await _service.CloseAsync(open.WindowHandle);

            Assert.AreEqual(EUIWindowState.Parked, window.Runtime.State);
            Assert.IsFalse(window.Token.IsCancellationRequested, "停放不得取消寿命令牌。");
            Assert.IsFalse(tree.IsDisposed, "停放期间子视图树必须保留。");
            Assert.AreEqual(0, widget.DisposedCount);

            var reopened = await _service.OpenAsync<LifetimeProbeWindow, UIEmptyArgs>("lifetime-probe", default);
            Assert.AreSame(window, reopened.Window);
            Assert.IsFalse(window.Token.IsCancellationRequested, "停放重开仍不得取消寿命令牌。");
        });

        /// <summary>
        /// 探针窗口：记录寿命令牌与销毁时的取消状态。
        /// </summary>
        private sealed class LifetimeProbeWindow : UIWindow
        {
            /// <summary>获取开窗时捕获的窗口寿命令牌。</summary>
            public CancellationToken Token { get; private set; }

            /// <summary>获取 OnDestroyed 时令牌是否已取消。</summary>
            public bool TokenCanceledOnDestroyed { get; private set; }

            /// <inheritdoc />
            protected override void OnViewReady(IUIView view)
            {
                Token = Context.LifetimeToken;
            }

            /// <inheritdoc />
            protected override void OnDestroyed()
            {
                TokenCanceledOnDestroyed = Token.IsCancellationRequested;
            }
        }
    }
}
