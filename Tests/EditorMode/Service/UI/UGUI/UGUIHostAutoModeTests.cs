using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;
using UnityEngine.TestTools;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.Tests.EditorMode.UGUI
{
    /// <summary>
    /// Auto 宿主模式：UI 根三档解析优先（绑定 → 同名场景根 → 兜底新建），OwnRoot 完全不碰 UI 根。
    /// </summary>
    public sealed class UGUIHostAutoModeTests
    {
        [SetUp]
        public void SetUp()
        {
            ResetBinding();
        }

        [TearDown]
        public void TearDown()
        {
            ResetBinding();
        }

        /// <summary>
        /// 原名：Auto_存在场景根_认领Canvas与相机
        /// </summary>
        [UnityTest]
        public IEnumerator Auto_SceneRootExists_AdoptsCanvasAndCamera() => UniTask.ToCoroutine(async () =>
        {
            var sceneRoot = CreateSceneRoot(out var canvas, out var camera);
            var host = new UGUIHost(new UGUIBackendDescriptor(EUIHostMode.Auto), LoadProbeView)
            {
                UILayer = 7
            };
            try
            {
                Assert.AreEqual(EUIErrorCode.None, host.Initialize().ErrorCode);
                Assert.AreSame(canvas, host.CanvasRoot);
                Assert.AreSame(camera, host.UICamera);
                Assert.AreEqual(7, canvas.gameObject.layer);
                Assert.AreEqual(7, host.SafeAreaRoot.gameObject.layer);

                var view = await host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"),
                    CancellationToken.None);
                Assert.IsTrue(view.Root.transform.IsChildOf(host.SafeAreaRoot));
                Assert.AreEqual(7, view.Root.layer);
                Assert.AreEqual(7, view.Root.transform.GetChild(0).gameObject.layer);

                host.Shutdown();
                Assert.IsTrue(canvas != null, "认领的 UICanvas 归场景所有，关停不得销毁。");
                Assert.IsTrue(camera != null, "认领的场景相机归场景所有，关停不得销毁。");
            }
            finally
            {
                host.Shutdown();
                UObject.DestroyImmediate(sceneRoot);
                if (camera != null)
                {
                    UObject.DestroyImmediate(camera.gameObject);
                }
            }
        });

        /// <summary>
        /// 原名：Auto_无场景根_首次建视图时自建画布与相机
        /// </summary>
        [UnityTest]
        public IEnumerator Auto_NoSceneRoot_CreatesCanvasAndCameraOnFirstView() => UniTask.ToCoroutine(async () =>
        {
            var host = new UGUIHost(new UGUIBackendDescriptor(EUIHostMode.Auto), LoadProbeView);
            try
            {
                Assert.AreEqual(EUIErrorCode.None, host.Initialize().ErrorCode);
                Assert.IsNull(host.CanvasRoot);

                var view = await host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"),
                    CancellationToken.None);

                Assert.IsNotNull(host.CanvasRoot);
                Assert.AreEqual("UGUIHost", host.CanvasRoot.name);
                Assert.IsNotNull(host.UICamera);
                Assert.IsTrue(view.Root.transform.IsChildOf(host.SafeAreaRoot));
                Assert.AreEqual(5, host.CanvasRoot.gameObject.layer);
                Assert.AreEqual(5, host.SafeAreaRoot.gameObject.layer);
                Assert.AreEqual(5, view.Root.layer);
                Assert.AreEqual(5, view.Root.transform.GetChild(0).gameObject.layer);
            }
            finally
            {
                host.Shutdown();
            }
        });

        /// <summary>
        /// 原名：OwnRoot_已登记UI根_画布仍留场景顶层
        /// </summary>
        [UnityTest]
        public IEnumerator OwnRoot_RegisteredUiRoot_CanvasStaysAtSceneTop() => UniTask.ToCoroutine(async () =>
        {
            var sceneRoot = CreateSceneRoot(out _, out var camera);
            var host = new UGUIHost(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), LoadProbeView);
            try
            {
                host.Initialize();
                await host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"), CancellationToken.None);

                Assert.AreNotSame(sceneRoot.transform, host.CanvasRoot.transform.parent,
                    "OwnRoot 声明了不认领 UI 根，画布不得被挂到根下。");
                Assert.IsNull(host.CanvasRoot.transform.parent);
            }
            finally
            {
                host.Shutdown();
                UObject.DestroyImmediate(sceneRoot);
                if (camera != null)
                {
                    UObject.DestroyImmediate(camera.gameObject);
                }
            }
        });

        private static GameObject CreateSceneRoot(out Canvas canvas, out Camera camera)
        {
            var root = new GameObject("UIRoot");
            var canvasObject = new GameObject("UICanvas", typeof(RectTransform), typeof(Canvas));
            canvasObject.transform.SetParent(root.transform, false);
            canvas = canvasObject.GetComponent<Canvas>();

            var cameraObject = new GameObject("UICamera");
            camera = cameraObject.AddComponent<Camera>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;

            root.AddComponent<UIRootBinding>().Internal_Bind();
            return root;
        }

        private static UniTask<GameObject> LoadProbeView(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var root = new GameObject("ProbeView", typeof(RectTransform));
            var child = new GameObject("Child", typeof(RectTransform));
            child.transform.SetParent(root.transform, false);
            return UniTask.FromResult(root);
        }

        private static void ResetBinding()
        {
            var registered = UIRootBinding.TryResolve();
            if (registered != null)
            {
                UObject.DestroyImmediate(registered.gameObject);
            }

            UIRootBinding.Internal_ResetForTests();
        }
    }
}
