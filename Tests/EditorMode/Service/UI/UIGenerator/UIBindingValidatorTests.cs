using System.Collections.Generic;
using NUnit.Framework;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.Editor.UIGenerator;
using UnityEngine;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.Tests.EditorMode.UIGenerator
{
    public sealed class UIBindingValidatorTests
    {
        [Test]
        public void Validate_数组来源含空组件_报错()
        {
            var data = new List<Moirai.Atropos.UI.UGUI.Binding.UIBindData>
            {
                new Moirai.Atropos.UI.UGUI.Binding.UIBindData("TabButtons", typeof(IButtonView),
                    typeof(Button[]), new Component[] { null }, true, false, "Tab")
            };

            var errors = new UIBindingValidator().Validate(data);

            Assert.IsNotEmpty(errors);
            StringAssert.Contains("TabButtons", errors[0]);
        }

        [Test]
        public void Validate_序列化类型缺失_报错()
        {
            var data = new List<Moirai.Atropos.UI.UGUI.Binding.UIBindData>
            {
                new Moirai.Atropos.UI.UGUI.Binding.UIBindData("NameLabel", typeof(ITextView), null,
                    new Component[] { null }, false, false, "Name")
            };

            var errors = new UIBindingValidator().Validate(data);

            Assert.IsNotEmpty(errors);
            StringAssert.Contains("NameLabel", errors[0]);
        }

        [Test]
        public void 校验类名_非法标识符与空值_报错()
        {
            Assert.IsNotEmpty(UIBindingValidator.ValidateClassName(null));
            Assert.IsNotEmpty(UIBindingValidator.ValidateClassName("1Bad"));
            Assert.IsEmpty(UIBindingValidator.ValidateClassName("GoodView"));
        }

        [Test]
        public void 校验输出目录_非Assets路径_报错()
        {
            Assert.IsNotEmpty(UIBindingValidator.ValidateOutputDirectory(null));
            Assert.IsNotEmpty(UIBindingValidator.ValidateOutputDirectory("AssetsX/Dir"));
            Assert.IsEmpty(UIBindingValidator.ValidateOutputDirectory("Assets/Generated"));
        }
    }
}
