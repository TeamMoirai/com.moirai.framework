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
    /// Auto 宿主模式：主场景 UGUIRootBinding 优先，缺失时回退 OwnRoot。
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

        [UnityTest]
        public IEnumerator Auto_存在场景根_认领Canvas与相机() => UniTask.ToCoroutine(async () =>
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

        [UnityTest]
        public IEnumerator Auto_场景根晚于Initialize出现_首次建视图时认领() => UniTask.ToCoroutine(async () =>
        {
            var host = new UGUIHost(new UGUIBackendDescriptor(EUIHostMode.Auto), LoadProbeView);
            GameObject sceneRoot = null;
            Camera camera = null;
            try
            {
                Assert.AreEqual(EUIErrorCode.None, host.Initialize().ErrorCode);
                Assert.IsNull(host.CanvasRoot, "场景根未就绪时 Auto 不抢先自建。");

                sceneRoot = CreateSceneRoot(out var canvas, out camera);
                var view = await host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"),
                    CancellationToken.None);

                Assert.AreSame(canvas, host.CanvasRoot);
                Assert.IsTrue(view.Root.transform.IsChildOf(host.SafeAreaRoot));
                Assert.AreEqual(5, canvas.gameObject.layer);
                Assert.AreEqual(5, view.Root.layer);
                Assert.AreEqual(5, view.Root.transform.GetChild(0).gameObject.layer);
            }
            finally
            {
                host.Shutdown();
                if (sceneRoot != null)
                {
                    UObject.DestroyImmediate(sceneRoot);
                }

                if (camera != null)
                {
                    UObject.DestroyImmediate(camera.gameObject);
                }
            }
        });

        [UnityTest]
        public IEnumerator Auto_无场景根_首次建视图时回退OwnRoot() => UniTask.ToCoroutine(async () =>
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

        [UnityTest]
        public IEnumerator UILayer_自建画布_宿主与视图统一到指定层() => UniTask.ToCoroutine(async () =>
        {
            var host = new UGUIHost(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), LoadProbeView)
            {
                UILayer = 7
            };
            try
            {
                Assert.AreEqual(EUIErrorCode.None, host.Initialize().ErrorCode);
                var view = await host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"),
                    CancellationToken.None);

                Assert.AreEqual(7, host.CanvasRoot.gameObject.layer);
                Assert.AreEqual(7, host.SafeAreaRoot.gameObject.layer);
                Assert.AreEqual(7, view.Root.layer);
                Assert.AreEqual(7, view.Root.transform.GetChild(0).gameObject.layer);
                Assert.AreNotEqual(0, host.UICamera.cullingMask & (1 << 7));
            }
            finally
            {
                host.Shutdown();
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

            root.AddComponent<UGUIRootBinding>().Internal_Bind(canvas);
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
            var binding = UGUIRootBinding.TryGetInstance();
            if (binding != null)
            {
                UObject.DestroyImmediate(binding.gameObject);
            }

            Moirai.Atropos.SingletonMono<UGUIRootBinding>.ResetStaticsForDomainReload();
        }
    }
}
