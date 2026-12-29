#if ENABLE_INPUT_SYSTEM
using System;
using Moirai.Atropos.Input;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Layouts;

namespace Service.Input
{
    /// <summary>
    /// 绑定路径重叠判定（<see cref="BindingPathOverlap"/>）单元测试：同一控件、派生设备布局、父子控件、别名归一、
    /// 不可解析路径的回退口径，以及资产范围内的冲突定位。
    /// </summary>
    /// <remarks>不依赖已连接设备；别名归一经测试期间注册的自定义设备布局验证。</remarks>
    [TestFixture]
    public sealed class BindingPathOverlapTests
    {
        private const string ALIAS_PAD_LAYOUT = "MoiraiTestAliasPad";

        private InputActionAsset _asset;

        [SetUp]
        public void SetUp()
        {
            _asset = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = new InputActionMap("Player");
            map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            // 按派生布局书写：引擎归一后的候选是 <Gamepad>/buttonSouth，两者指向同一控件
            map.AddAction("Roll", InputActionType.Button, "<DualShockGamepad>/buttonSouth");
            map.AddAction("Submit", InputActionType.Button, "<Keyboard>/enter");
            _asset.AddActionMap(map);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_asset);
            _asset = null;
            if (InputSystem.LoadLayout(ALIAS_PAD_LAYOUT) != null) InputSystem.RemoveLayout(ALIAS_PAD_LAYOUT);
        }

        [Test]
        public void Compare_DerivedDeviceLayout_ReturnsSame()
        {
            // 引擎归一后的候选是 <Gamepad>/...，资产里按派生布局书写的绑定指向同一控件
            Assert.AreEqual(EBindingPathOverlap.Same, BindingPathOverlap.Compare("<DualShockGamepad>/buttonSouth", "<Gamepad>/buttonSouth"));
            Assert.AreEqual(EBindingPathOverlap.Same, BindingPathOverlap.Compare("<Gamepad>/buttonSouth", "<DualShockGamepad>/buttonSouth"));
        }

        [Test]
        public void Compare_ParentAndChildControls_ReturnsNested()
        {
            Assert.AreEqual(EBindingPathOverlap.Nested, BindingPathOverlap.Compare("<Gamepad>/dpad", "<Gamepad>/dpad/up"));
            Assert.AreEqual(EBindingPathOverlap.Nested, BindingPathOverlap.Compare("<Gamepad>/dpad/up", "<Gamepad>/dpad"));
            Assert.IsTrue(BindingPathOverlap.Overlaps("<Gamepad>/dpad", "<Gamepad>/dpad/up"), "父子控件算部分重叠");
        }

        [Test]
        public void Compare_LayoutAlias_ResolvesToCanonicalControl()
        {
            InputSystem.RegisterLayout<AliasPad>(ALIAS_PAD_LAYOUT);

            Assert.AreEqual(EBindingPathOverlap.Same, BindingPathOverlap.Compare("<" + ALIAS_PAD_LAYOUT + ">/confirm", "<" + ALIAS_PAD_LAYOUT + ">/primary"),
                "别名与规范名指向同一控件");
            Assert.AreEqual(EBindingPathOverlap.None, BindingPathOverlap.Compare("<" + ALIAS_PAD_LAYOUT + ">/confirm", "<" + ALIAS_PAD_LAYOUT + ">/back"),
                "别名解析不会把不同控件误判为同一控件");
        }

        [Test]
        public void FindConflict_SameControlOnOtherAction_LocatesConflictedAction()
        {
            var submit = _asset.FindAction("Player/Submit");

            int conflicted = BindingPathOverlap.FindConflict(_asset, submit, "<Keyboard>/space", false, out var conflictAction);

            Assert.AreEqual(0, conflicted, "冲突定位到占用方绑定的索引");
            Assert.IsNotNull(conflictAction);
            Assert.AreEqual("Jump", conflictAction.name);
        }

        /// <summary>
        /// 带控件别名的测试设备：<c>confirm</c> 是 <c>primary</c> 的别名。
        /// </summary>
        private sealed class AliasPad : InputDevice
        {
            [InputControl(name = "primary", layout = "Button", aliases = new[] { "confirm" })]
            public ButtonControl primary;

            [InputControl(name = "back", layout = "Button")]
            public ButtonControl back;
        }
    }
}
#endif
