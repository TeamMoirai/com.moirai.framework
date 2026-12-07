using System;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;
using Moirai.Atropos.UI.UGUI;
using Moirai.Atropos.UI.UITK;
using UnityEngine;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.Tests.PlayMode.UITK
{
    /// <summary>
    /// 跨后端混用测试：UGUI/UITK/Fake 交替开窗——共享窗口栈、模态压制与深度仲裁后端中立。
    /// </summary>
    /// <remarks>
    /// FairyGUI 用例按运行库探测可用性条件执行（运行库未安装时 Ignore，安装后自动纳入）。
    /// </remarks>
    public sealed class MixedBackendTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
            UIWindowRegistry.Register(typeof(ModalUGUIWindow),
                new UIWindowDescriptor((int)EUILayer.Popup, false, false, (byte)EUIModal.Inherit, 10, 0f),
                () => new ModalUGUIWindow());
            UIWindowRegistry.Register(typeof(ModalUITKWindow),
                new UIWindowDescriptor((int)EUILayer.Popup, false, false, (byte)EUIModal.Inherit, 10, 0f),
                () => new ModalUITKWindow());
            UIWindowRegistry.Register(typeof(ModalFakeWindow),
                new UIWindowDescriptor((int)EUILayer.Popup, false, false, (byte)EUIModal.Inherit, 10, 0f),
                () => new ModalFakeWindow());
        }

        [TearDown]
        public void TearDown()
        {
            UIWindowRegistry.ResetForTests();
        }

        [UnityTest]
        public IEnumerator UGUI与UITK交替打开_只有顶层可交互() => UniTask.ToCoroutine(async () =>
        {
            var service = new UIServiceBuilder().WithBackend(new UGUIBackendFactory(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), LoadProbeView))
                .WithBackend(new UITKBackendFactory(LoadProbeUITKView)).Build();
            await service.OpenAsync<ModalUGUIWindow, EmptyArgs>("ugui", default, new UIOpenOptions("ugui"), CancellationToken.None);
            await service.OpenAsync<ModalUITKWindow, EmptyArgs>("uitk", default, new UIOpenOptions("uitk"), CancellationToken.None);

            Assert.IsFalse(service.GetWindow("ugui").Runtime.Interactable,
                "UITK 模态窗压下后 UGUI 底层不可交互。");
            Assert.IsTrue(service.GetWindow("uitk").Runtime.Interactable,
                "顶层 UITK 窗口可交互。");

            await service.CloseAsync(service.GetWindow("uitk").Handle, default, CancellationToken.None);

            Assert.IsTrue(service.GetWindow("ugui").Runtime.Interactable,
                "顶层关闭后 UGUI 底层恢复交互。");
            service.ShutdownForTests();
        });

        [UnityTest]
        public IEnumerator 三后端交替打开_只有顶层可交互() => UniTask.ToCoroutine(async () =>
        {
            var service = new UIServiceBuilder().WithBackend(new UGUIBackendFactory(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), LoadProbeView))
                .WithBackend(new UITKBackendFactory(LoadProbeUITKView))
                .WithFakeBackend(EUIBackendCapability.Window).Build();
            await service.OpenAsync<ModalUGUIWindow, EmptyArgs>("ugui", default, new UIOpenOptions("ugui"), CancellationToken.None);
            await service.OpenAsync<ModalUITKWindow, EmptyArgs>("uitk", default, new UIOpenOptions("uitk"), CancellationToken.None);
            await service.OpenAsync<ModalFakeWindow, EmptyArgs>("fake", default, new UIOpenOptions("fake"), CancellationToken.None);

            Assert.IsFalse(service.GetWindow("ugui").Runtime.Interactable);
            Assert.IsFalse(service.GetWindow("uitk").Runtime.Interactable);
            Assert.IsTrue(service.GetWindow("fake").Runtime.Interactable);

            await service.CloseAsync(service.GetWindow("fake").Handle, default, CancellationToken.None);
            await service.CloseAsync(service.GetWindow("uitk").Handle, default, CancellationToken.None);

            Assert.IsTrue(service.GetWindow("ugui").Runtime.Interactable);
            service.ShutdownForTests();
        });

        [UnityTest]
        public IEnumerator 跨后端视图_深度按开启序递增() => UniTask.ToCoroutine(async () =>
        {
            var service = new UIServiceBuilder().WithBackend(new UGUIBackendFactory(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), LoadProbeView))
                .WithBackend(new UITKBackendFactory(LoadProbeUITKView))
                .WithFakeBackend(EUIBackendCapability.Window).Build();
            await service.OpenAsync<ModalUGUIWindow, EmptyArgs>("ugui", default, new UIOpenOptions("ugui"), CancellationToken.None);
            await service.OpenAsync<ModalUITKWindow, EmptyArgs>("uitk", default, new UIOpenOptions("uitk"), CancellationToken.None);
            await service.OpenAsync<ModalFakeWindow, EmptyArgs>("fake", default, new UIOpenOptions("fake"), CancellationToken.None);

            var uguiDepth = service.GetWindow("ugui").Runtime.Depth;
            var uitkDepth = service.GetWindow("uitk").Runtime.Depth;
            var fakeDepth = service.GetWindow("fake").Runtime.Depth;

            Assert.Less(uguiDepth, uitkDepth, "逻辑深度按开启序递增（UGUI < UITK）。");
            Assert.Less(uitkDepth, fakeDepth, "逻辑深度按开启序递增（UITK < Fake）。");

            service.ShutdownForTests();
        });

        [UnityTest]
        public IEnumerator 跨后端输入_只投递顶层窗口的焦点目标() => UniTask.ToCoroutine(async () =>
        {
            var service = new UIServiceBuilder().WithBackend(new UGUIBackendFactory(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), LoadProbeView))
                .WithBackend(new UITKBackendFactory(LoadProbeUITKView))
                .WithFakeBackend(EUIBackendCapability.Window).Build();
            await service.OpenAsync<ModalUGUIWindow, EmptyArgs>("ugui", default, new UIOpenOptions("ugui"), CancellationToken.None);
            await service.OpenAsync<ModalUITKWindow, EmptyArgs>("uitk", default, new UIOpenOptions("uitk"), CancellationToken.None);

            var topFocus = new ProbeFocusTarget { OwnerHandle = service.GetTopWindow().Handle };
            service.FocusCoordinator.SetFocus(topFocus);
            var bottomFocus = new ProbeFocusTarget { OwnerHandle = service.GetWindow("ugui").Handle };
            service.FocusCoordinator.SetFocus(bottomFocus);
            service.FocusCoordinator.SetFocus(topFocus);

            service.InputCoordinator.Dispatch(new UIInputEvent(EUIInputKind.Submit, UIInputDirection.None));

            Assert.AreEqual(1, topFocus.SubmitCount, "输入只投递当前焦点目标（顶层）。");
            Assert.AreEqual(0, bottomFocus.SubmitCount, "非焦点目标不收输入。");
            service.ShutdownForTests();
        });

        [UnityTest]
        public IEnumerator 模态压制_后端级压制位随模态翻转() => UniTask.ToCoroutine(async () =>
        {
            // 捕获工厂产物：验证 IUIBackend.SetInteractionBlocked 路径（SynchronizeModalSuppression 触发）。
            UITKBackend uitkBackend = null;
            var service = new UIServiceBuilder()
                .WithBackend(new UGUIBackendFactory(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), LoadProbeView))
                .WithBackend(new CapturingUITKFactory(LoadProbeUITKView, backend => uitkBackend = backend))
                .Build();

            // 开窗路径惰性初始化后端：先开模态窗，断言工厂已产出实例且压制位翻转。
            var open = await service.OpenAsync<ModalUITKWindow, EmptyArgs>("uitk", default,
                new UIOpenOptions("uitk"), CancellationToken.None);

            Assert.IsTrue(open.IsSuccess, "UITK 模态窗应开启成功。");
            Assert.IsNotNull(uitkBackend, "工厂应已创建 UITK 后端实例。");
            Assert.IsTrue(uitkBackend.IsInteractionBlocked, "模态窗入栈后须收到 SetInteractionBlocked(true)。");

            await service.CloseAsync(open.WindowHandle, default, CancellationToken.None);

            Assert.IsFalse(uitkBackend.IsInteractionBlocked, "模态关闭后压制位应复位为假。");
            service.ShutdownForTests();
        });

        /// <summary>
        /// 捕获工厂：创建 UITK 后端的同时把实例交给测试断言。
        /// </summary>
        private sealed class CapturingUITKFactory : IUIBackendFactory
        {
            /// <summary>视图内容装载器。</summary>
            private readonly Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> _viewLoader;

            /// <summary>实例捕获回调。</summary>
            private readonly Action<UITKBackend> _onCreated;

            /// <summary>
            /// 构造捕获工厂。
            /// </summary>
            /// <param name="viewLoader">视图内容装载器。</param>
            /// <param name="onCreated">实例捕获回调。</param>
            public CapturingUITKFactory(
                Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> viewLoader,
                Action<UITKBackend> onCreated)
            {
                _viewLoader = viewLoader;
                _onCreated = onCreated;
            }

            /// <inheritdoc />
            public IUIBackend Create()
            {
                var backend = new UITKBackend(new UITKBackendDescriptor(), _viewLoader);
                _onCreated?.Invoke(backend);
                return backend;
            }
        }

        /// <summary>
        /// 模态探针窗口（UGUI 后端）。
        /// </summary>
        private sealed class ModalUGUIWindow : UIWindow
        {
        }

        /// <summary>
        /// 模态探针窗口（UITK 后端）。
        /// </summary>
        private sealed class ModalUITKWindow : UIWindow
        {
        }

        /// <summary>
        /// 模态探针窗口（Fake 后端）。
        /// </summary>
        private sealed class ModalFakeWindow : UIWindow
        {
        }

        /// <summary>
        /// 空参数占位。
        /// </summary>
        private readonly struct EmptyArgs
        {
        }

        /// <summary>
        /// 探针焦点目标：记录提交次数。
        /// </summary>
        private sealed class ProbeFocusTarget : IUIFocusTarget
        {
            public UIWindowHandle OwnerHandle { get; set; }

            /// <summary>提交计数。</summary>
            public int SubmitCount { get; private set; }

            public bool IsFocusable => true;

            public void OnFocus()
            {
            }

            public void OnBlur()
            {
            }

            public IUIFocusTarget GetNext(UIInputDirection direction)
            {
                return null;
            }

            public void HandleInput(UIInputEvent input)
            {
                if (input.Kind == EUIInputKind.Submit)
                {
                    SubmitCount++;
                }
            }
        }
        private static UniTask<GameObject> LoadProbeView(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return UniTask.FromResult(new GameObject("ProbeUGUIView", typeof(RectTransform)));
        }

        private static UniTask<VisualElement> LoadProbeUITKView(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return UniTask.FromResult(new VisualElement { name = request.WindowId + "_Content" });
        }
    }
}
