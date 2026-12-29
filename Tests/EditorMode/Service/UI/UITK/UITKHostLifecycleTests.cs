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

        /// <summary>
        /// 原名：Shutdown_EditMode_立即销毁自有宿主对象
        /// </summary>
        [Test]
        public void Shutdown_EditMode_DestroysOwnedHostObjects()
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

        /// <summary>
        /// 原名：Initialize_存在场景UI根_宿主挂到该根下
        /// </summary>
        [Test]
        public void Initialize_SceneUiRootExists_MountsHostUnderRoot()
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

    }
}
