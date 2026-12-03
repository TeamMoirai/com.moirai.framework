using NUnit.Framework;
using Moirai.Atropos.UI.UITK;
using UnityEngine;
using UnityEngine.UIElements;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.Tests.EditorMode.UITK
{
    public sealed class UITKHostLifecycleTests
    {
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
            root.AddComponent<Moirai.Atropos.UI.UGUI.UGUIRootBinding>().Internal_Bind();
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
                Moirai.Atropos.SingletonMono<Moirai.Atropos.UI.UGUI.UGUIRootBinding>
                    .ResetStaticsForDomainReload();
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
