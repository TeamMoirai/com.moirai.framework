using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Tests.EditorMode.Contracts
{
    public sealed class UIWindowHandleTests
    {
        /// <summary>
        /// 原名：Equals_同Id同代次_返回真
        /// </summary>
        [Test]
        public void Equals_SameIdAndGeneration_ReturnsTrue()
        {
            var left = new UIWindowHandle(7, 3);
            var right = new UIWindowHandle(7, 3);
            Assert.AreEqual(left, right);
        }

        /// <summary>
        /// 原名：Default_不是有效句柄
        /// </summary>
        [Test]
        public void Default_IsNotValidHandle()
        {
            Assert.IsFalse(default(UIWindowHandle).IsValid);
        }
    }
}
