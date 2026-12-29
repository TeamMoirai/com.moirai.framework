using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    public sealed class AttributeContractTests
    {
        /// <summary>
        /// 原名：Bind_空属性名_拒绝构造
        /// </summary>
        [Test]
        public void Bind_EmptyPropertyName_ThrowsOnConstruction()
        {
            Assert.Throws<ArgumentException>(() => new BindAttribute(""));
        }

        /// <summary>
        /// 原名：Bind_合法属性名_保存名称与模式
        /// </summary>
        [Test]
        public void Bind_ValidPropertyName_PreservesNameAndMode()
        {
            var attribute = new BindAttribute("Health", BindingMode.TwoWay);

            Assert.AreEqual("Health", attribute.PropertyName);
            Assert.AreEqual(BindingMode.TwoWay, attribute.Mode);
        }

        /// <summary>
        /// 原名：ViewModel_空类型_拒绝构造
        /// </summary>
        [Test]
        public void ViewModel_NullType_ThrowsOnConstruction()
        {
            Assert.Throws<ArgumentException>(() => new ViewModelAttribute(null));
        }

    }
}
