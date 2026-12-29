using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Loading;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Loading
{
    /// <summary>
    /// Loading 服务契约：引用计数归零才收起、Dispose 幂等、超时/取消/页面级联四路收口、最短展示。
    /// </summary>
    public sealed class UILoadingServiceTests
    {
        private ProbePresenter _presenter;
        private DefaultUIBackend _service;

        [SetUp]
        public void SetUp()
        {
            _presenter = new ProbePresenter();
            _service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window)
                .WithLoadingPresenter(_presenter, minDisplaySeconds: 1f).Build();
        }

        [TearDown]
        public void TearDown()
        {
            _service?.ShutdownForTests();
            _service = null;
        }

        /// <summary>
        /// 原名：并发Acquire同OwnerId_引用计数正确_归零才关窗
        /// </summary>
        [UnityTest]
        public IEnumerator Acquire_SameOwner_RefCountDropsToZeroBeforeHiding() => UniTask.ToCoroutine(async () =>
        {
            var owner = new object();
            var first = _service.Loading.Acquire(new UILoadingRequest(owner));
            var second = _service.Loading.Acquire(new UILoadingRequest(owner));

            Assert.AreEqual(2, _service.Loading.ActiveCount);
            Assert.IsTrue(_presenter.IsShowing, "首个租约必须展示。");

            first.Dispose();
            Assert.AreEqual(1, _service.Loading.ActiveCount);
            Assert.IsTrue(_presenter.IsShowing, "计数未归零不得收起。");

            second.Dispose();
            Assert.AreEqual(0, _service.Loading.ActiveCount);
            _service.Tick(0f, 2f);
            Assert.IsFalse(_presenter.IsShowing, "计数归零且最短展示满足后收起。");
            Assert.AreEqual(1, _presenter.HideCount);
            await UniTask.Yield();
        });

        /// <summary>
        /// 原名：最短展示时间内提前Dispose_视觉仍满足最短时长
        /// </summary>
        [UnityTest]
        public IEnumerator Dispose_BeforeMinDisplay_KeepsShowingUntilMinimum() => UniTask.ToCoroutine(() =>
        {
            var lease = _service.Loading.Acquire(new UILoadingRequest());
            lease.Dispose();

            Assert.IsTrue(_service.Loading.IsShowing, "最短展示未满足保持展示。");
            Assert.AreEqual(0, _presenter.HideCount, "最短展示未满足不得立即收起。");

            _service.Tick(0f, 0.5f);
            Assert.AreEqual(0, _presenter.HideCount);

            _service.Tick(0f, 1f);
            Assert.AreEqual(1, _presenter.HideCount, "最短展示满足后收起。");
            return UniTask.CompletedTask;
        });

        /// <summary>
        /// 原名：超时未释放_按超时策略强制关闭
        /// </summary>
        [UnityTest]
        public IEnumerator Acquire_UnreleasedPastTimeout_ForcesRelease() => UniTask.ToCoroutine(() =>
        {
            var lease = _service.Loading.Acquire(new UILoadingRequest(timeoutSeconds: 2f));
            _service.Tick(0f, 1f);
            Assert.AreEqual(1, _service.Loading.ActiveCount, "未超时保持。");

            _service.Tick(0f, 1.5f);
            Assert.AreEqual(0, _service.Loading.ActiveCount, "超时强制释放。");
            Assert.IsTrue(lease.IsDisposed);
            Assert.IsFalse(_presenter.IsShowing);
            return UniTask.CompletedTask;
        });

        /// <summary>
        /// 原名：Shutdown时在途Lease_视觉立即收起
        /// </summary>
        [UnityTest]
        public IEnumerator Shutdown_WithActiveLease_HidesImmediately() => UniTask.ToCoroutine(() =>
        {
            _service.Loading.Acquire(new UILoadingRequest());
            Assert.IsTrue(_presenter.IsShowing);

            _service.ShutdownForTests();

            Assert.IsFalse(_presenter.IsShowing, "关停立即收起视觉。");
            Assert.AreEqual(0, _service.Loading.ActiveCount);
            return UniTask.CompletedTask;
        });

        /// <summary>
        /// 可控展示器：记录展示/收起与在屏态。
        /// </summary>
        private sealed class ProbePresenter : IUILoadingPresenter
        {
            /// <summary>获取展示次数。</summary>
            public int ShowCount { get; private set; }

            /// <summary>获取收起次数。</summary>
            public int HideCount { get; private set; }

            /// <summary>获取是否在屏（按 Show/Hide 差值）。</summary>
            public bool IsShowing { get; private set; }

            /// <inheritdoc />
            public void ShowLoading(UILoadingVisual visual)
            {
                ShowCount++;
                IsShowing = true;
            }

            /// <inheritdoc />
            public void HideLoading()
            {
                HideCount++;
                IsShowing = false;
            }
        }
    }
}
