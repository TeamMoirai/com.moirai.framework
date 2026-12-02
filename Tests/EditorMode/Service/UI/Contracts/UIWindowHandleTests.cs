using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Tests.EditorMode.Contracts
{
    public sealed class UIWindowHandleTests
    {
        [Test]
        public void Equals_同Id同代次_返回真()
        {
            var left = new UIWindowHandle(7, 3);
            var right = new UIWindowHandle(7, 3);
            Assert.AreEqual(left, right);
        }

        [Test]
        public void Equals_代次不同_返回假()
        {
            var left = new UIWindowHandle(7, 3);
            var right = new UIWindowHandle(7, 4);
            Assert.AreNotEqual(left, right);
        }

        [Test]
        public void Default_不是有效句柄()
        {
            Assert.IsFalse(default(UIWindowHandle).IsValid);
        }
    }
}
