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

        /// <summary>
        /// 原名：OpenAsync_后端能力缺失_不压栈
        /// </summary>
        [UnityTest]
        public IEnumerator OpenAsync_MissingBackendCapability_DoesNotPush() => UniTask.ToCoroutine(async () =>
        {
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();

            var result = await service.OpenAsync<RequiresDragDropWindow, EmptyArgs>("missing", default, default, CancellationToken.None);

            Assert.AreEqual(EUIErrorCode.BackendCapabilityMissing, result.ErrorCode);
            Assert.AreEqual(0, service.Diagnostics.OpenWindowCount);
            Assert.IsFalse(service.HasWindow("missing"));
        });

        /// <summary>
        /// 原名：OpenAsync_成功_窗口压栈且状态Opened
        /// </summary>
        [UnityTest]
        public IEnumerator OpenAsync_Success_PushesWindowAsOpened() => UniTask.ToCoroutine(async () =>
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

        /// <summary>
        /// 原名：OpenAsync_装载失败_回滚出栈且状态Failed
        /// </summary>
        [UnityTest]
        public IEnumerator OpenAsync_LoadFailure_RollsBackAndMarksFailed() => UniTask.ToCoroutine(async () =>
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

        /// <summary>
        /// 原名：CloseAsync_关窗_出栈且状态Destroyed
        /// </summary>
        [UnityTest]
        public IEnumerator CloseAsync_Close_PopsAndMarksDestroyed() => UniTask.ToCoroutine(async () =>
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

        /// <summary>
        /// 原名：HandleSystemBack_优先关闭模态窗
        /// </summary>
        [UnityTest]
        public IEnumerator HandleSystemBack_ModalWindow_ClosesModalFirst() => UniTask.ToCoroutine(async () =>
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

        /// <summary>
        /// 登记模态档探针窗口（Popup 层强制模态）。
        /// </summary>
        private static void RegisterModalWindow()
        {
            UIWindowRegistry.Register(typeof(ModalServiceWindow),
                new UIWindowDescriptor((int)Moirai.Atropos.UI.Contracts.EUILayer.Popup, false, false, (byte)Moirai.Atropos.UI.Contracts.EUIModal.Modal, 0f),
                () => new ModalServiceWindow());
        }

        /// <summary>
        /// 构造默认假后端服务。
        /// </summary>
        private static DefaultUIBackend NewDefaultService()
        {
            return new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
        }

        /// <summary>
        /// 要求拖放能力的探针窗口。
        /// </summary>
        private sealed class RequiresDragDropWindow : UIWindow
        {
            /// <summary>声明必需能力：拖放。</summary>
            public override EUIBackendCapability RequiredCapabilities => EUIBackendCapability.DragDrop;
        }

        /// <summary>
        /// 模态档探针窗口（测试内显式注册 Popup 层强制模态）。
        /// </summary>
        private sealed class ModalServiceWindow : UIWindow
        {
        }

        /// <summary>
        /// 常规探针窗口。
        /// </summary>
        private sealed class ProbeServiceWindow : UIWindow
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
