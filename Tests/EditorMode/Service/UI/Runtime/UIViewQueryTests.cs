using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// 视图能力查询契约：相机与命中判定走可选接口，Core/Access 不引用具体后端类型。
    /// </summary>
    public sealed class UIViewQueryTests
    {
        private GameObject _cameraObject;

        [TearDown]
        public void TearDown()
        {
            if (_cameraObject != null)
            {
                Object.DestroyImmediate(_cameraObject);
                _cameraObject = null;
            }
        }

        [Test]
        public void UICamera_经能力查询_不依赖具体后端类型()
        {
            _cameraObject = new GameObject("ui-camera");
            var camera = _cameraObject.AddComponent<Camera>();
            var service = new UIServiceBuilder().WithBackend(new FixedFactory(new CameraBackend(camera))).Build();
            ((IServiceLifecycle)service).Initialize();

            Assert.AreSame(camera, service.UICamera);
        }

        [Test]
        public void UICamera_后端无相机能力_返回空()
        {
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window).Build();
            ((IServiceLifecycle)service).Initialize();

            Assert.IsNull(service.UICamera);
        }

        [Test]
        public void ContainsViewObject_命中根与子物体_排除外部对象()
        {
            var root = new GameObject("modal-root");
            var child = new GameObject("child");
            child.transform.SetParent(root.transform);
            var outside = new GameObject("outside");
            try
            {
                var view = new UGUIView(root, null, null, null);

                Assert.IsTrue(view.ContainsViewObject(root));
                Assert.IsTrue(view.ContainsViewObject(child));
                Assert.IsFalse(view.ContainsViewObject(outside));
                Assert.IsFalse(view.ContainsViewObject(null));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(outside);
            }
        }

        /// <summary>
        /// 固定返回同一实例的后端工厂。
        /// </summary>
        private sealed class FixedFactory : IUIBackendFactory
        {
            private readonly IUIBackend _backend;

            public FixedFactory(IUIBackend backend)
            {
                _backend = backend;
            }

            public IUIBackend Create() => _backend;
        }

        /// <summary>
        /// 具备相机能力的探针后端。
        /// </summary>
        private sealed class CameraBackend : IUIBackend, IUIViewCamera
        {
            private readonly IUIBackendDescriptor _descriptor =
                new UIBackendDescriptor("cam", "Cam", EUIBackendCapability.Window, 0, 0);

            private readonly Camera _camera;

            public CameraBackend(Camera camera)
            {
                _camera = camera;
            }

            public IUIBackendDescriptor Descriptor => _descriptor;

            public Camera Camera => _camera;

            public EUIErrorCode Initialize() => EUIErrorCode.None;

            public IUIHost CreateHost() => null;

            public UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct) =>
                UniTask.FromResult<IUIView>(new UIFakeView());

            public bool IsInteractionBlocked { get; private set; }

            public void SetInteractionBlocked(bool isBlocked)
            {
                IsInteractionBlocked = isBlocked;
            }

            public void Shutdown()
            {
            }
        }
    }
}
