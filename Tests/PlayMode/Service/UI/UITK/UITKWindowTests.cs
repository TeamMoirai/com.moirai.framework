using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using System.Threading;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UITK;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.Tests.PlayMode.UITK
{
    /// <summary>
    /// UITK 独立 Host/窗口测试：Host 自建 UIDocument + PanelSettings，宿主根挂到 UI 根下统一编组。
    /// </summary>
    public sealed class UITKWindowTests
    {
        [SetUp]
        public void SetUp()
        {
            UIRootBinding.Internal_ResetForTests();
            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _host = new UITKHost(new UITKBackendDescriptor(), LoadProbeView, _panelSettings);
        }

        [TearDown]
        public void TearDown()
        {
            _host?.Shutdown();
            _host = null;
            if (_panelSettings != null)
            {
                UObject.Destroy(_panelSettings);
                _panelSettings = null;
            }

            var registered = UIRootBinding.TryResolve();
            if (registered != null)
            {
                UObject.Destroy(registered.gameObject);
            }

            UIRootBinding.Internal_ResetForTests();
        }

        private UITKHost _host;
        private PanelSettings _panelSettings;

        [UnityTest]
        public IEnumerator Initialize_创建独立UIDocument宿主()
        {
            var result = _host.Initialize();

            Assert.AreEqual(EUIErrorCode.None, result.ErrorCode);
            Assert.IsNotNull(_host.PanelSettings);
            Assert.IsNotNull(_host.Root);
            yield break;
        }

        [UnityTest]
        public IEnumerator CreateHost_挂到UI根下统一编组()
        {
            _host.Initialize();

            var sceneRoot = UIRootBinding.TryResolve();
            Assert.IsNotNull(sceneRoot, "Auto 模式下宿主解析必须给出 UI 根。");
            Assert.AreSame(sceneRoot, _host.Root.transform.parent,
                "UITK 宿主须挂到 UI 根下与 UGUI 统一编组。");
            yield break;
        }

        [UnityTest]
        public IEnumerator CreateView_返回视图并挂载文档根() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = await _host.CreateView(new UIViewLoadRequest("probe", "uitk", "UIT/probe"), CancellationToken.None);

            Assert.IsNotNull(view);
            Assert.IsNotNull(((UITKView)view).Root);
        });

        [UnityTest]
        public IEnumerator View_SetVisible_控制根元素可见() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UITKView)await _host.CreateView(new UIViewLoadRequest("probe", "uitk", "UIT/probe"), CancellationToken.None);

            view.SetVisible(false);
            Assert.AreEqual(DisplayStyle.None, view.Root.style.display.value, "隐藏后应为 None。");

            view.SetVisible(true);
            Assert.AreEqual(DisplayStyle.Flex, view.Root.style.display.value);
        });

        [UnityTest]
        public IEnumerator View_SetDepth_更新Document排序() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UITKView)await _host.CreateView(new UIViewLoadRequest("probe", "uitk", "UIT/probe"), CancellationToken.None);

            view.SetDepth(42);

            Assert.AreEqual(42, view.Document.sortingOrder);
        });

        [UnityTest]
        public IEnumerator View_SetInteractable_控制根元素拾取() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UITKView)await _host.CreateView(new UIViewLoadRequest("probe", "uitk", "UIT/probe"), CancellationToken.None);

            view.SetInteractable(false);
            Assert.AreEqual(DisplayStyle.Flex, view.PickingElement.style.display.value, "关闭交互时遮挡层必须可见。");
            Assert.AreEqual(PickingMode.Position, view.PickingElement.pickingMode,
                "关闭交互时必须拦截指向底层的拾取。");

            view.SetInteractable(true);
            Assert.AreEqual(PickingMode.Ignore, view.PickingElement.pickingMode,
                "开启交互时遮挡层必须放行内容控件。");
        });

        [UnityTest]
        public IEnumerator View_Park_隐藏并保留模板缓存() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UITKView)await _host.CreateView(new UIViewLoadRequest("probe", "uitk", "UIT/probe"), CancellationToken.None);
            var document = view.Document;

            view.Park();

            Assert.IsFalse(document.enabled, "停放应禁用文档壳。");
        });

        [UnityTest]
        public IEnumerator View_Park再显示_视图根重新挂回当前文档根() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UITKView)await _host.CreateView(new UIViewLoadRequest("probe", "uitk", "UIT/probe"),
                CancellationToken.None);

            view.Park();
            view.SetVisible(true);

            Assert.IsNotNull(view.Root.panel, "重开后面板必须重新挂载。");
            Assert.AreSame(view.Document.rootVisualElement, view.Root.parent);
            _host.Shutdown();
        });

        [UnityTest]
        public IEnumerator View_Destroy_销毁文档壳() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UITKView)await _host.CreateView(new UIViewLoadRequest("probe", "uitk", "UIT/probe"), CancellationToken.None);
            var document = view.Document;

            view.Destroy();

            // 同步事实：视图根已脱离面板，文档壳已禁用（宿主根销毁由 Shutdown 负责）。
            Assert.IsNull(view.Root.panel, "销毁后视图根应脱离面板。");
            Assert.IsTrue(view.Document == null);
            Assert.IsFalse(document.enabled, "销毁后文档壳应禁用。");
        });

        [UnityTest]
        public IEnumerator CreateView_多窗口_文档与深度彼此独立() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var first = (UITKView)await _host.CreateView(
                new UIViewLoadRequest("first", "uitk", "UIT/first"), CancellationToken.None);
            var second = (UITKView)await _host.CreateView(
                new UIViewLoadRequest("second", "uitk", "UIT/second"), CancellationToken.None);

            Assert.AreNotSame(first.Document, second.Document, "每个窗口必须持有独立 UIDocument。");
            first.SetDepth(10);
            second.SetDepth(20);
            Assert.AreEqual(10, first.Document.sortingOrder);
            Assert.AreEqual(20, second.Document.sortingOrder);
        });

        [UnityTest]
        public IEnumerator View_Park_只停放当前窗口文档() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var first = (UITKView)await _host.CreateView(
                new UIViewLoadRequest("first", "uitk", "UIT/first"), CancellationToken.None);
            var second = (UITKView)await _host.CreateView(
                new UIViewLoadRequest("second", "uitk", "UIT/second"), CancellationToken.None);

            first.Park();

            Assert.IsFalse(first.Document.enabled);
            Assert.IsTrue(second.Document.enabled, "停放一个窗口不得禁用其他窗口文档。");

            first.SetVisible(true);
            Assert.IsTrue(first.Document.enabled, "停放重开必须恢复当前窗口文档。");
        });

        [UnityTest]
        public IEnumerator View_Destroy_只销毁当前窗口文档() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var first = (UITKView)await _host.CreateView(
                new UIViewLoadRequest("first", "uitk", "UIT/first"), CancellationToken.None);
            var second = (UITKView)await _host.CreateView(
                new UIViewLoadRequest("second", "uitk", "UIT/second"), CancellationToken.None);
            var secondDocument = second.Document;

            first.Destroy();

            Assert.IsTrue(first.Document == null, "销毁后当前文档必须解除引用。");
            Assert.IsTrue(secondDocument.enabled, "销毁一个窗口不得禁用其他窗口文档。");
            Assert.IsNotNull(second.Root.panel, "其他窗口内容必须仍在面板中。");
        });

        [UnityTest]
        public IEnumerator View_统一UI层_宿主与文档壳使用指定层() => UniTask.ToCoroutine(async () =>
        {
            var host = new UITKHost(new UITKBackendDescriptor(), LoadProbeView, _panelSettings, 7);
            host.Initialize();
            var view = (UITKView)await host.CreateView(new UIViewLoadRequest("probe", "uitk", "UIT/probe"),
                CancellationToken.None);

            Assert.AreEqual(7, host.Root.layer);
            Assert.AreEqual(7, view.Document.gameObject.layer);
            host.Shutdown();
        });

        [UnityTest]
        public IEnumerator CreateView_资产缺失_抛结构化失败() => UniTask.ToCoroutine(async () =>
        {
            var host = new UITKHost(new UITKBackendDescriptor(),
                static (request, ct) => UniTask.FromResult<VisualElement>(null), _panelSettings);
            try
            {
                host.Initialize();
                try
                {
                    await host.CreateView(new UIViewLoadRequest("missing", "uitk", "UIT/missing"),
                        CancellationToken.None);
                    Assert.Fail("资产缺失必须拒绝创建视图。");
                }
                catch (UIException exception)
                {
                    Assert.AreEqual(EUIErrorCode.ViewAssetMissing, exception.ErrorCode);
                }
            }
            finally
            {
                host.Shutdown();
            }
        });

        [UnityTest]
        public IEnumerator CreateView_已取消_不创建文档壳() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var childCount = _host.Root.transform.childCount;
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            try
            {
                await _host.CreateView(new UIViewLoadRequest("cancelled", "uitk", "UIT/cancelled"),
                    cancellation.Token);
                Assert.Fail("已取消请求不得创建视图。");
            }
            catch (OperationCanceledException)
            {
            }

            Assert.AreEqual(childCount, _host.Root.transform.childCount);
        });

        [UnityTest]
        public IEnumerator Backend_装载视图_返回IUIView() => UniTask.ToCoroutine(async () =>
        {
            var backend = new UITKBackend(new UITKBackendDescriptor(), LoadProbeView);
            Assert.AreEqual(EUIErrorCode.None, backend.Initialize());

            var view = await backend.LoadViewAsync(new UIViewLoadRequest("probe", "uitk", "UIT/probe"), CancellationToken.None);

            Assert.IsNotNull(view);
            backend.Shutdown();
        });

        [UnityTest]
        public IEnumerator Shutdown_销毁全部宿主对象() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            await _host.CreateView(new UIViewLoadRequest("probe", "uitk", "UIT/probe"), CancellationToken.None);
            var root = _host.Root.gameObject;

            _host.Shutdown();
            await UniTask.Yield();

            Assert.IsTrue(root == null);
            Assert.IsNull(_host.PanelSettings);
        });

        private static UniTask<VisualElement> LoadProbeView(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return UniTask.FromResult(new VisualElement { name = request.WindowId + "_Content" });
        }
    }
}
