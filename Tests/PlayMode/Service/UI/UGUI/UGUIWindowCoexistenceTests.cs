using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.PlayMode.UGUI
{
    /// <summary>
    /// UGUI 独立 Host/视图共存测试：Host 自建 Canvas/Camera/Raycaster，不依赖旧 UIService.UIRoot。
    /// </summary>
    /// <remarks>含 await 的用例统一经 <see cref="UniTask.ToCoroutine"/> 包装（迭代器内禁止 await）。</remarks>
    public sealed class UGUIWindowCoexistenceTests
    {
        [SetUp]
        public void SetUp()
        {
            _host = new UGUIHost(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), LoadProbeView);
        }

        [TearDown]
        public void TearDown()
        {
            _host?.Shutdown();
            _host = null;
        }

        private UGUIHost _host;

        [UnityTest]
        public IEnumerator Initialize_创建独立CanvasRoot()
        {
            var result = _host.Initialize();

            Assert.AreEqual(EUIErrorCode.None, result.ErrorCode);
            Assert.IsNotNull(_host.CanvasRoot);
            Assert.IsNotNull(_host.UICamera);
            yield break;
        }

        [UnityTest]
        public IEnumerator CreateView_视图挂载到安全区根() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UGUIView)await _host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"), CancellationToken.None);
            await UniTask.Yield();

            Assert.IsNotNull(view);
            Assert.IsTrue(view.Root.transform.IsChildOf(_host.SafeAreaRoot));
        });

        [UnityTest]
        public IEnumerator View_SetVisible_切换Canvas启用() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UGUIView)await _host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"), CancellationToken.None);

            view.SetVisible(false);
            Assert.IsFalse(view.ViewCanvas.enabled);

            view.SetVisible(true);
            Assert.IsTrue(view.ViewCanvas.enabled);
        });

        [UnityTest]
        public IEnumerator View_SetDepth_更新sortingOrder() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UGUIView)await _host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"), CancellationToken.None);

            view.SetDepth(42);

            Assert.AreEqual(42, view.ViewCanvas.sortingOrder);
        });

        [UnityTest]
        public IEnumerator View_SetInteractable_切换Raycaster与CanvasGroup() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UGUIView)await _host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"), CancellationToken.None);

            view.SetInteractable(false);
            Assert.IsFalse(view.ViewRaycaster.enabled);
            Assert.IsFalse(view.ViewCanvasGroup.interactable);

            view.SetInteractable(true);
            Assert.IsTrue(view.ViewRaycaster.enabled);
            Assert.IsTrue(view.ViewCanvasGroup.interactable);
        });

        [UnityTest]
        public IEnumerator View_Park_禁用根节点() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UGUIView)await _host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"), CancellationToken.None);

            view.Park();

            Assert.IsFalse(view.Root.activeSelf);
        });

        [UnityTest]
        public IEnumerator View_Destroy_销毁根节点() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UGUIView)await _host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"), CancellationToken.None);
            var root = view.Root;

            view.Destroy();
            await UniTask.Yield();

            Assert.IsTrue(root == null);
        });

        [UnityTest]
        public IEnumerator Backend_装载视图_返回IUIView() => UniTask.ToCoroutine(async () =>
        {
            var backend = new UGUIBackend(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), LoadProbeView);
            Assert.AreEqual(EUIErrorCode.None, backend.Initialize());

            var view = await backend.LoadViewAsync(new UIViewLoadRequest("probe", "ugui", "UI/probe"), CancellationToken.None);
            await UniTask.Yield();

            Assert.IsNotNull(view);
            backend.Shutdown();
        });

        [UnityTest]
        public IEnumerator Host_ApplySafeArea_调整安全区偏移()
        {
            _host.Initialize();

            _host.ApplySafeArea(10f, 20f, 30f, 40f);

            var safeArea = _host.SafeAreaRoot;
            Assert.AreEqual(10f, safeArea.offsetMin.x);
            Assert.AreEqual(40f, safeArea.offsetMin.y);
            Assert.AreEqual(-30f, safeArea.offsetMax.x);
            Assert.AreEqual(-20f, safeArea.offsetMax.y);
            yield break;
        }

        [UnityTest]
        public IEnumerator Shutdown_销毁全部Host对象() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            await _host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"), CancellationToken.None);
            var canvasRoot = _host.CanvasRoot.gameObject;
            var camera = _host.UICamera.gameObject;

            _host.Shutdown();
            await UniTask.Yield();

            Assert.IsTrue(canvasRoot == null);
            Assert.IsTrue(camera == null);
            Assert.IsNull(_host.CanvasRoot);
            Assert.IsNull(_host.UICamera);
        });
        private static UniTask<GameObject> LoadProbeView(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return UniTask.FromResult(new GameObject("ProbeView", typeof(RectTransform)));
        }
    }
}
