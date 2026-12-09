using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// ViewModel 激活契约：Opened 激活、Parked 停用保留、Destroy 停用并释放，重开重新激活且配平。
    /// </summary>
    public sealed class UIViewModelActivationTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            UIWindowRegistry.ResetForTests();
        }

        [UnityTest]
        public IEnumerator OpenClose_停放重开_激活停用恰好配平() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.Register(typeof(ActivationWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0, -1f),
                () => new ActivationWindow());
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();

            var first = await service.OpenAsync<ActivationWindow, UIEmptyArgs>("a", default, default, CancellationToken.None);
            var window = (ActivationWindow)first.Window;
            Assert.IsTrue(window.ViewModel.IsActivated, "开启后 VM 必须激活。");
            Assert.IsFalse(window.ViewModel.IsDisposed);

            await service.CloseAsync(first.WindowHandle);
            Assert.IsFalse(window.ViewModel.IsActivated, "停放必须停用 VM。");
            Assert.IsFalse(window.ViewModel.IsDisposed, "停放保留 VM。");

            var second = await service.OpenAsync<ActivationWindow, UIEmptyArgs>("a", default, default, CancellationToken.None);
            Assert.IsTrue(window.ViewModel.IsActivated, "重开重新激活。");
            Assert.AreEqual(2, window.ActivatedCount, "开启各触发一次激活。");
            Assert.AreEqual(1, window.DeactivatedCount);
            Assert.AreSame(first.Window, second.Window);
        });

        [UnityTest]
        public IEnumerator Close_销毁档_先停用后释放VM() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.Register(typeof(ActivationWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0, 0f),
                () => new ActivationWindow());
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();

            var open = await service.OpenAsync<ActivationWindow, UIEmptyArgs>("a", default, default, CancellationToken.None);
            var window = (ActivationWindow)open.Window;

            await service.CloseAsync(open.WindowHandle);

            Assert.IsFalse(window.ViewModel.IsActivated);
            Assert.IsTrue(window.ViewModel.IsDisposed, "销毁必须释放 VM。");
            Assert.AreEqual(1, window.DeactivatedCount, "先停用再释放，停用只一次。");
        });

        [UnityTest]
        public IEnumerator Shutdown_销毁全部窗口_VM停用并释放() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.Register(typeof(ActivationWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0, -1f),
                () => new ActivationWindow());
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();

            var open = await service.OpenAsync<ActivationWindow, UIEmptyArgs>("a", default, default, CancellationToken.None);
            var window = (ActivationWindow)open.Window;
            await service.CloseAsync(open.WindowHandle);
            Assert.AreEqual(EUIWindowState.Parked, window.Runtime.State);

            service.ShutdownForTests();

            Assert.AreEqual(EUIWindowState.Destroyed, window.Runtime.State);
            Assert.IsTrue(window.ViewModel.IsDisposed, "关停必须释放停放窗口的 VM。");
        });

        /// <summary>
        /// 携带探针 VM 的窗口。
        /// </summary>
        private sealed class ActivationWindow : UIWindow, IUIWindowActivation
        {
            /// <summary>获取探针 ViewModel。</summary>
            public ProbeViewModel ViewModel { get; } = new ProbeViewModel();

            /// <summary>获取激活次数。</summary>
            public int ActivatedCount { get; private set; }

            /// <summary>获取停用次数。</summary>
            public int DeactivatedCount { get; private set; }

            /// <inheritdoc />
            protected override void OnActivated()
            {
                ActivatedCount++;
                ViewModel.Activate();
            }

            /// <inheritdoc />
            protected override void OnDeactivated()
            {
                DeactivatedCount++;
                ViewModel.Deactivate();
            }

            /// <inheritdoc />
            protected override void OnWindowDisposed()
            {
                ViewModel.Dispose();
            }
        }

        /// <summary>
        /// 激活探针 ViewModel。
        /// </summary>
        private sealed class ProbeViewModel : ViewModelBase
        {
        }
    }
}
