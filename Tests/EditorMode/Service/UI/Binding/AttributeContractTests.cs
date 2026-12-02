using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    public sealed class AttributeContractTests
    {
        [Test]
        public void Bind_空属性名_拒绝构造()
        {
            Assert.Throws<ArgumentException>(() => new BindAttribute(""));
        }

        [Test]
        public void Bind_null属性名_拒绝构造()
        {
            Assert.Throws<ArgumentException>(() => new BindAttribute(null));
        }

        [Test]
        public void Bind_合法属性名_保存名称与模式()
        {
            var attribute = new BindAttribute("Health", BindingMode.TwoWay);

            Assert.AreEqual("Health", attribute.PropertyName);
            Assert.AreEqual(BindingMode.TwoWay, attribute.Mode);
        }

        [Test]
        public void Bind_缺省模式_为单向()
        {
            var attribute = new BindAttribute("Health");

            Assert.AreEqual(BindingMode.OneWay, attribute.Mode);
        }

        [Test]
        public void Command_空命令名_拒绝构造()
        {
            Assert.Throws<ArgumentException>(() => new CommandAttribute(""));
        }

        [Test]
        public void Command_合法命令名_保存名称()
        {
            var attribute = new CommandAttribute("UseItem");

            Assert.AreEqual("UseItem", attribute.CommandName);
        }

        [Test]
        public void CollectionBind_空属性名_拒绝构造()
        {
            Assert.Throws<ArgumentException>(() => new CollectionBindAttribute(""));
        }

        [Test]
        public void CollectionBind_合法属性名_保存名称()
        {
            var attribute = new CollectionBindAttribute("Items");

            Assert.AreEqual("Items", attribute.PropertyName);
        }

        [Test]
        public void ViewModel_空类型_拒绝构造()
        {
            Assert.Throws<ArgumentException>(() => new ViewModelAttribute(null));
        }

        [Test]
        public void ViewModel_合法类型_保存类型()
        {
            var attribute = new ViewModelAttribute(typeof(AttributeContractTests));

            Assert.AreEqual(typeof(AttributeContractTests), attribute.ViewModelType);
        }
    }
}
