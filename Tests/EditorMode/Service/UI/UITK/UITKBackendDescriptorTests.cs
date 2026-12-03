using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UITK;

namespace Moirai.Atropos.UI.Tests.EditorMode.UITK
{
    public sealed class UITKBackendDescriptorTests
    {
        [Test]
        public void Descriptor_只声明已实现能力()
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
