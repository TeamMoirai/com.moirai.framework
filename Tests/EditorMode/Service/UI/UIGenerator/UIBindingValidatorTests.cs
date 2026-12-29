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
        /// <summary>
        /// 原名：Validate_数组来源含空组件_报错
        /// </summary>
        [Test]
        public void Validate_ArraySourceWithNullComponent_ReportsError()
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

        /// <summary>
        /// 原名：校验类名_非法标识符与空值_报错
        /// </summary>
        [Test]
        public void ValidateClassName_InvalidIdentifierOrNull_ReportsError()
        {
            Assert.IsNotEmpty(UIBindingValidator.ValidateClassName(null));
            Assert.IsNotEmpty(UIBindingValidator.ValidateClassName("1Bad"));
            Assert.IsEmpty(UIBindingValidator.ValidateClassName("GoodView"));
        }

    }
}
