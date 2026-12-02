using NUnit.Framework;
using Moirai.Atropos.UI.UITK;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Moirai.Atropos.UI.UITK.Tests.EditorMode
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
                Object.DestroyImmediate(panelSettings);
            }
        }
    }
}
