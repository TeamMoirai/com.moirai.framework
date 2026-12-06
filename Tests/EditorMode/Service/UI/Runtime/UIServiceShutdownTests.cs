using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    public sealed class UIServiceShutdownTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
            UIBackendCatalog.ResetForTests();
        }

        [UnityTest]
        public IEnumerator Shutdown_关闭窗口并清理焦点_后续开窗不可用() => UniTask.ToCoroutine(async () =>
        {
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
            var open = await service.OpenAsync<ShutdownWindow, ShutdownArgs>("shutdown", new ShutdownArgs(1));
            var target = new ProbeFocusTarget { OwnerHandle = open.WindowHandle };
            service.FocusCoordinator.SetFocus(target);

            service.ShutdownForTests();

            Assert.IsFalse(service.HasWindow("shutdown"));
            Assert.IsNull(service.FocusCoordinator.CurrentFocus);
            Assert.AreEqual(1, service.Diagnostics.CloseWindowCount);
            var rejected = await service.OpenAsync<ShutdownWindow, ShutdownArgs>("shutdown", new ShutdownArgs(2));
            Assert.AreEqual(EUIErrorCode.BackendUnavailable, rejected.ErrorCode);
        });

        [UnityTest]
        public IEnumerator Revive_AfterShutdown_RebuildsCancellationAndAcceptsOpen() => UniTask.ToCoroutine(async () =>
        {
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
            var lifecycle = (IServiceLifecycle)service;
            lifecycle.Initialize();

            lifecycle.Destroy();
            lifecycle.Initialize();

            var result = await service.OpenAsync<ShutdownWindow, ShutdownArgs>("revive", new ShutdownArgs(1));
            Assert.IsTrue(result.IsSuccess, "复活后的 UI 服务须重建令牌并接受开窗：" + result.ErrorCode);
        });

        [UnityTest]
        public IEnumerator Shutdown_取消在途装载_结果Cancelled且不留栈() => UniTask.ToCoroutine(async () =>
        {
            var backend = new ProbeBackend(EUIBackendCapability.Window) { DelayLoad = true };
            var service = new UIServiceBuilder().WithBackend(new ProbeBackendFactory(backend)).Build();
            var opening = service.OpenAsync<ShutdownWindow, ShutdownArgs>("shutdown", new ShutdownArgs(1));
            await UniTask.Yield();

            service.ShutdownForTests();
            var result = await opening;

            Assert.AreEqual(EUIErrorCode.Cancelled, result.ErrorCode);
            Assert.IsFalse(service.HasWindow("shutdown"));
            Assert.IsTrue(backend.ShutdownCalled);
        });

        [UnityTest]
        public IEnumerator Shutdown_Loading与Parked并存_全部清理且在途结果完成() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.Register(typeof(ShutdownWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0, -1f),
                () => new ShutdownWindow());
            var backend = new UIConcurrencyTestSupport.GatedBackend();
            var service = new UIServiceBuilder().WithBackend(new ProbeBackendFactory(backend)).Build();
            backend.HoldNextLoad = false;
            var parked = await service.OpenAsync<ShutdownWindow, ShutdownArgs>("parked", new ShutdownArgs(1));
            Assert.IsTrue(parked.IsSuccess, parked.ErrorCode.ToString());
            await service.CloseAsync(parked.WindowHandle);
            Assert.AreEqual(EUIWindowState.Parked, parked.Window.Runtime.State);

            backend.HoldNextLoad = true;
            var loading = service.OpenAsync<ShutdownWindow, ShutdownArgs>("loading", new ShutdownArgs(2));
            await UniTask.Yield();
            Assert.AreEqual(2, backend.LoadCount, "停放档开窗与挂起开窗各计一次装载。");

            service.ShutdownForTests();
            var loadingResult = await loading;

            Assert.AreEqual(EUIErrorCode.Cancelled, loadingResult.ErrorCode);
            Assert.AreEqual(0, service.Ledger.GetAllWindows().Count, "关停后账本不得残留 Parked/Loading 窗口。");
            Assert.AreEqual(EUIWindowState.Destroyed, parked.Window.Runtime.State);
        });

        [UnityTest]
        public IEnumerator OpenAsync_后端初始化失败_返回BackendUnavailable并关停后端() => UniTask.ToCoroutine(async () =>
        {
            var backend = new ProbeBackend(EUIBackendCapability.Window)
            {
                InitializeError = EUIErrorCode.BackendUnavailable
            };
            var service = new UIServiceBuilder().WithBackend(new ProbeBackendFactory(backend)).Build();

            var result = await service.OpenAsync<ShutdownWindow, ShutdownArgs>("shutdown", new ShutdownArgs(1));

            Assert.AreEqual(EUIErrorCode.BackendUnavailable, result.ErrorCode);
            Assert.IsFalse(service.HasWindow("shutdown"));
            Assert.IsTrue(backend.ShutdownCalled);
        });

        [UnityTest]
        public IEnumerator 组合根_注入为空时回退公开目录并按优先级排序() => UniTask.ToCoroutine(async () =>
        {
            var shutdownOrder = new List<string>();
            var low = new RecordingBackend("low", EUIBackendCapability.Window, 5, 1, shutdownOrder);
            var high = new RecordingBackend("high", EUIBackendCapability.Window, 0, 0, shutdownOrder);
            UIBackendCatalog.Register("low", new UIBackendDescriptor("low", "Low", EUIBackendCapability.Window, 5, 1), new FixedFactory(low));
            UIBackendCatalog.Register("high", new UIBackendDescriptor("high", "High", EUIBackendCapability.Window, 0, 0), new FixedFactory(high));

            var service = new UIServiceBuilder().WithCatalogBackends().WithDefaultBackendId("low").Build();
            var result = await service.OpenAsync<ShutdownWindow, ShutdownArgs>("catalog", new ShutdownArgs(1));

            Assert.IsTrue(result.IsSuccess);
            Assert.IsTrue(high.InitializeCalled);
            Assert.IsTrue(low.InitializeCalled);
            service.ShutdownForTests();
            Assert.AreEqual("high", shutdownOrder[0]);
            Assert.AreEqual("low", shutdownOrder[1]);
        });

        private sealed class FixedFactory : IUIBackendFactory
        {
            private readonly IUIBackend _backend;
            public FixedFactory(IUIBackend backend) { _backend = backend; }
            public IUIBackend Create() => _backend;
        }

        private sealed class RecordingBackend : IUIBackend
        {
            private readonly IUIBackendDescriptor _descriptor;
            private readonly List<string> _order;
            public RecordingBackend(string id, EUIBackendCapability caps, int initPriority, int shutdownPriority, List<string> order)
            {
                _descriptor = new UIBackendDescriptor(id, id, caps, initPriority, shutdownPriority);
                _order = order;
            }
            public IUIBackendDescriptor Descriptor => _descriptor;
            public bool InitializeCalled { get; private set; }
            public EUIErrorCode Initialize() { InitializeCalled = true; return EUIErrorCode.None; }
            public IUIHost CreateHost() => null;
            public UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct) => UniTask.FromResult<IUIView>(new UIFakeView());
            public bool IsInteractionBlocked { get; private set; }

            public void SetInteractionBlocked(bool isBlocked) { IsInteractionBlocked = isBlocked; }

            public void Shutdown() { _order.Add(_descriptor.Id); }
        }

        private sealed class ShutdownWindow : UIWindow, IUIWindow<ShutdownArgs>
        {
            public void SetArgs(ShutdownArgs args)
            {
            }

            public void OnViewReady(IUIView view)
            {
            }

            public void BindView(IUIView view, IBindingScope scope)
            {
            }

            public void OnOpened()
            {
            }

            public void OnClosing()
            {
            }

            public void OnParked()
            {
            }

            public void OnDestroyed()
            {
            }

            public void OnOpenFailed()
            {
            }
        }

        private readonly struct ShutdownArgs : IUIParameterSet
        {
            public ShutdownArgs(int value)
            {
                Value = value;
            }

            public int Value { get; }
        }

        private sealed class ProbeFocusTarget : IUIFocusTarget
        {
            public UIWindowHandle OwnerHandle { get; set; }
            public bool IsFocusable => true;

            public void OnFocus()
            {
            }

            public void OnBlur()
            {
            }

            public IUIFocusTarget GetNext(UIInputDirection direction) => null;

            public void HandleInput(UIInputEvent input)
            {
            }
        }

        private sealed class ProbeBackend : IUIBackend
        {
            private readonly IUIBackendDescriptor _descriptor;

            public ProbeBackend(EUIBackendCapability capabilities)
            {
                _descriptor = new UIBackendDescriptor("probe", "Probe", capabilities, 0, 0);
            }

            public IUIBackendDescriptor Descriptor => _descriptor;
            public EUIErrorCode InitializeError { get; set; }
            public bool DelayLoad { get; set; }
            public bool ShutdownCalled { get; private set; }

            public EUIErrorCode Initialize() => InitializeError;

            public IUIHost CreateHost() => null;

            public async UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct)
            {
                if (DelayLoad)
                {
                    await UniTask.WaitUntilCanceled(ct);
                }

                return new UIFakeView();
            }

            public bool IsInteractionBlocked { get; private set; }

            public void SetInteractionBlocked(bool isBlocked) { IsInteractionBlocked = isBlocked; }

            public void Shutdown()
            {
                ShutdownCalled = true;
            }
        }

        private sealed class ProbeBackendFactory : IUIBackendFactory
        {
            private readonly IUIBackend _backend;

            public ProbeBackendFactory(IUIBackend backend)
            {
                _backend = backend;
            }

            public IUIBackend Create() => _backend;
        }
    }
}
