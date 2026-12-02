using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    public sealed class UIServiceContractTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
        }

        [UnityTest]
        public IEnumerator OpenAsync_后端能力缺失_不压栈() => UniTask.ToCoroutine(async () =>
        {
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();

            var result = await service.OpenAsync<RequiresDragDropWindow, EmptyArgs>("missing", default, default, CancellationToken.None);

            Assert.AreEqual(EUIErrorCode.BackendCapabilityMissing, result.ErrorCode);
            Assert.AreEqual(0, service.Diagnostics.OpenWindowCount);
            Assert.IsFalse(service.HasWindow("missing"));
        });

        [UnityTest]
        public IEnumerator OpenAsync_成功_窗口压栈且状态Opened() => UniTask.ToCoroutine(async () =>
        {
            var service = NewDefaultService();

            var result = await service.OpenAsync<ProbeServiceWindow, EmptyArgs>("probe", default, default, CancellationToken.None);

            Assert.IsTrue(result.IsSuccess);
            Assert.IsNotNull(result.Window);
            Assert.AreEqual(EUIWindowState.Opened, result.Window.Runtime.State);
            Assert.IsTrue(result.Window.Runtime.Visible);
            Assert.IsNotNull(result.Window.View);
            Assert.IsTrue(service.HasWindow("probe"));
            Assert.AreSame(result.Window, service.GetWindow("probe"));
            Assert.AreEqual(1, service.Diagnostics.OpenWindowCount);
        });

        [UnityTest]
        public IEnumerator OpenAsync_重复开窗_复用现有窗口() => UniTask.ToCoroutine(async () =>
        {
            var service = NewDefaultService();
            var first = await service.OpenAsync<ProbeServiceWindow, EmptyArgs>("probe", default, default, CancellationToken.None);

            var second = await service.OpenAsync<ProbeServiceWindow, EmptyArgs>("probe", default, default, CancellationToken.None);

            Assert.IsTrue(second.IsSuccess);
            Assert.AreSame(first.Window, second.Window);
            Assert.AreEqual(1, service.Diagnostics.OpenWindowCount);
        });

        [UnityTest]
        public IEnumerator OpenAsync_装载失败_回滚出栈且状态Failed() => UniTask.ToCoroutine(async () =>
        {
            var backend = new UIFakeBackend(new UIFakeBackendDescriptor(EUIBackendCapability.Window));
            backend.NextLoadError = EUIErrorCode.LoadFailed;
            var service = new UIServiceBuilder().WithBackend(new UIFakeBackendFactory(backend)).Build();

            var result = await service.OpenAsync<ProbeServiceWindow, EmptyArgs>("probe", default, default, CancellationToken.None);

            Assert.AreEqual(EUIErrorCode.LoadFailed, result.ErrorCode);
            Assert.IsNull(result.Window);
            Assert.IsFalse(service.HasWindow("probe"));
            Assert.AreEqual(1, service.Diagnostics.OpenFailureCount);
            Assert.AreEqual(0, service.Diagnostics.OpenWindowCount);
        });

        [UnityTest]
        public IEnumerator CloseAsync_关窗_出栈且状态Destroyed() => UniTask.ToCoroutine(async () =>
        {
            var service = NewDefaultService();
            var open = await service.OpenAsync<ProbeServiceWindow, EmptyArgs>("probe", default, default, CancellationToken.None);
            var view = open.Window.View;

            await service.CloseAsync(open.WindowHandle, default, CancellationToken.None);

            Assert.IsFalse(service.HasWindow("probe"));
            Assert.AreEqual(1, service.Diagnostics.CloseWindowCount);
            Assert.IsNotNull(view);
            Assert.IsTrue(((UIFakeView)view).Destroyed);
        });

        [Test]
        public void ShowUISync_同步开窗_句柄有效()
        {
            var service = NewDefaultService();

            var handle = service.ShowUISync<ProbeServiceWindow, EmptyArgs>("probe", default, default);

            Assert.IsTrue(handle.IsValid);
            Assert.IsTrue(service.HasWindow("probe"));
        }

        [UnityTest]
        public IEnumerator GetTopWindow_返回栈顶() => UniTask.ToCoroutine(async () =>
        {
            var service = NewDefaultService();
            await service.OpenAsync<ProbeServiceWindow, EmptyArgs>("bottom", default, default, CancellationToken.None);
            var second = await service.OpenAsync<SecondServiceWindow, EmptyArgs>("top", default, default, CancellationToken.None);

            Assert.AreSame(second.Window, service.GetTopWindow());
        });

        [UnityTest]
        public IEnumerator HandleSystemBack_优先关闭模态窗() => UniTask.ToCoroutine(async () =>
        {
            var service = NewDefaultService();
            RegisterModalWindow();
            var page = await service.OpenAsync<ProbeServiceWindow, EmptyArgs>("page", default, default, CancellationToken.None);
            var modal = await service.OpenAsync<ModalServiceWindow, EmptyArgs>("modal", default, default, CancellationToken.None);

            var handled = service.HandleSystemBack();

            Assert.IsTrue(handled);
            Assert.IsFalse(service.HasWindow("modal"));
            Assert.IsTrue(service.HasWindow("page"));
        });

        [UnityTest]
        public IEnumerator HandleSystemBack_模态关尽后回退页面() => UniTask.ToCoroutine(async () =>
        {
            var service = NewDefaultService();
            RegisterModalWindow();
            await service.OpenAsync<ProbeServiceWindow, EmptyArgs>("page", default, default, CancellationToken.None);
            await service.OpenAsync<ModalServiceWindow, EmptyArgs>("modal", default, default, CancellationToken.None);

            Assert.IsTrue(service.HandleSystemBack());
            var second = service.HandleSystemBack();

            Assert.IsTrue(second);
            Assert.IsFalse(service.HasWindow("page"));
            Assert.IsFalse(service.HasWindow("modal"));
        });

        [Test]
        public void HandleSystemBack_无窗_返回假()
        {
            var service = NewDefaultService();

            Assert.IsFalse(service.HandleSystemBack());
        }

        /// <summary>登记模态档探针窗口（Popup 层强制模态）。</summary>
        private static void RegisterModalWindow()
        {
            UIWindowRegistry.Register(typeof(ModalServiceWindow),
                new UIWindowDescriptor((int)Moirai.Atropos.UI.Contracts.EUILayer.Popup, false, false, (byte)Moirai.Atropos.UI.Contracts.EUIModal.Modal, 10, 0f),
                () => new ModalServiceWindow());
        }

        [UnityTest]
        public IEnumerator OpenClose_重开_复用停放窗口() => UniTask.ToCoroutine(async () =>
        {
            var service = NewDefaultService();
            // 永久停放档（CacheTimeToDestroy=-1）：关窗保留实例，重开走 0GC 复用路径。
            UIWindowRegistry.Register(typeof(ProbeServiceWindow),
                new UIWindowDescriptor((int)Moirai.Atropos.UI.Contracts.EUILayer.UI, false, false, (byte)Moirai.Atropos.UI.Contracts.EUIModal.Inherit, 10, -1f),
                () => new ProbeServiceWindow());

            var first = await service.OpenAsync<ProbeServiceWindow, EmptyArgs>("probe", default, default, CancellationToken.None);
            await service.CloseAsync(first.WindowHandle, default, CancellationToken.None);

            Assert.IsFalse(service.HasWindow("probe"));
            Assert.AreEqual(EUIWindowState.Parked, first.Window.Runtime.State);

            var second = await service.OpenAsync<ProbeServiceWindow, EmptyArgs>("probe", default, default, CancellationToken.None);

            Assert.IsTrue(second.IsSuccess);
            Assert.AreSame(first.Window, second.Window);
            Assert.AreSame(first.Window.View, second.Window.View);
            Assert.AreEqual(EUIWindowState.Opened, second.Window.Runtime.State);
            Assert.IsTrue(second.Window.Runtime.Visible);
        });

        /// <summary>构造默认假后端服务。</summary>
        private static UIService NewDefaultService()
        {
            return new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
        }

        /// <summary>要求拖放能力的探针窗口。</summary>
        private sealed class RequiresDragDropWindow : UIWindow
        {
            /// <summary>声明必需能力：拖放。</summary>
            public override EUIBackendCapability RequiredCapabilities => EUIBackendCapability.DragDrop;
        }

        /// <summary>模态档探针窗口（测试内显式注册 Popup 层强制模态）。</summary>
        private sealed class ModalServiceWindow : UIWindow
        {
        }

        /// <summary>常规探针窗口。</summary>
        private sealed class ProbeServiceWindow : UIWindow
        {
        }

        /// <summary>第二个探针窗口。</summary>
        private sealed class SecondServiceWindow : UIWindow
        {
        }

        /// <summary>空参数占位。</summary>
        private readonly struct EmptyArgs
        {
        }
    }
}
