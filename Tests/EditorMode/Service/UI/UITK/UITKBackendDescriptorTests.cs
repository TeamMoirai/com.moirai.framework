using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UITK;

namespace Moirai.Atropos.UI.Tests.EditorMode.UITK
{
    public sealed class UITKBackendDescriptorTests
    {
        /// <summary>
        /// 原名：Descriptor_只声明已实现能力
        /// </summary>
        [Test]
        public void Descriptor_DeclaresOnlyImplementedCapabilities()
        {
            var expected = EUIBackendCapability.Window
                           | EUIBackendCapability.Text
                           | EUIBackendCapability.Image
                           | EUIBackendCapability.Button
                           | EUIBackendCapability.Input
                           | EUIBackendCapability.List
                           | EUIBackendCapability.SafeArea;

            Assert.AreEqual(expected, new UITKBackendDescriptor().Capabilities);
        }
    }
}
