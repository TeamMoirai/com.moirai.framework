using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UITK;
using UnityEngine;
using UnityEngine.UIElements;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.Tests.EditorMode.UITK
{
    public sealed class UITKHostLifecycleTests
    {
        [SetUp]
        public void SetUp()
        {
            UIRootBinding.Internal_ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            var registered = UIRootBinding.TryResolve();
            if (registered != null)
            {
                UObject.DestroyImmediate(registered.gameObject);
            }

            UIRootBinding.Internal_ResetForTests();
        }

        [Test]
        public void Shutdown_EditMode_立即销毁自有宿主对象()
        {
            var host = new UITKHost(new UITKBackendDescriptor());
            Assert.IsTrue(host.Initialize().IsSuccess);
            var root = host.Root;
            var panelSettings = host.PanelSettings;

            host.Shutdown();

            Assert.IsTrue(root == null);
            Assert.IsTrue(panelSettings == null);
            Assert.IsNull(host.Root);
            Assert.IsNull(host.PanelSettings);
        }

        [Test]
        public void Initialize_存在场景UI根_宿主挂到该根下()
        {
            var root = new GameObject("UIRoot");
            root.AddComponent<UIRootBinding>().Internal_Bind();
            var panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            var host = new UITKHost(new UITKBackendDescriptor(), null, panelSettings);
            try
            {
                Assert.IsTrue(host.Initialize().IsSuccess);
                Assert.AreSame(root.transform, host.Root.transform.parent);
            }
            finally
            {
                host.Shutdown();
                UObject.DestroyImmediate(root);
                UObject.DestroyImmediate(panelSettings);
                UIRootBinding.Internal_ResetForTests();
            }
        }

        [Test]
        public void Initialize_OwnRoot_宿主保持场景顶层不挂UI根()
        {
            var root = new GameObject("UIRoot");
            root.AddComponent<UIRootBinding>().Internal_Bind();
            var panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            var host = new UITKHost(new UITKBackendDescriptor(EUIHostMode.OwnRoot), null, panelSettings);
            try
            {
                Assert.IsTrue(host.Initialize().IsSuccess);
                Assert.IsNull(host.Root.transform.parent, "OwnRoot 声明了不认领 UI 根。");
            }
            finally
            {
                host.Shutdown();
                UObject.DestroyImmediate(root);
                UObject.DestroyImmediate(panelSettings);
                UIRootBinding.Internal_ResetForTests();
            }
        }

        [Test]
        public void Shutdown_EditMode_不销毁外部面板配置()
        {
            var panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            var host = new UITKHost(new UITKBackendDescriptor(), null, panelSettings);
            try
            {
                Assert.IsTrue(host.Initialize().IsSuccess);

                host.Shutdown();

                Assert.IsNotNull(panelSettings);
                Assert.IsNull(host.PanelSettings);
            }
            finally
            {
                host.Shutdown();
                UObject.DestroyImmediate(panelSettings);
            }
        }
    }
}
