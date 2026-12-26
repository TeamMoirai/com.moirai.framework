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
        public void Compare_IdenticalPaths_ReturnsSame()
        {
            Assert.AreEqual(EBindingPathOverlap.Same, BindingPathOverlap.Compare("<Keyboard>/space", "<Keyboard>/space"));
            Assert.AreEqual(EBindingPathOverlap.Same, BindingPathOverlap.Compare("<Keyboard>/space", "<Keyboard>/Space"), "路径比较忽略大小写");
        }

        [Test]
        public void Compare_DifferentControlsOnSameDevice_ReturnsNone()
        {
            Assert.AreEqual(EBindingPathOverlap.None, BindingPathOverlap.Compare("<Keyboard>/space", "<Keyboard>/enter"));
        }

        [Test]
        public void Compare_SameControlOnUnrelatedDevices_ReturnsNone()
        {
            Assert.AreEqual(EBindingPathOverlap.None, BindingPathOverlap.Compare("<Keyboard>/space", "<Gamepad>/space"));
        }

        [TestCase("")]
        [TestCase(null)]
        public void Compare_EmptyPath_ReturnsNone(string empty)
        {
            // 空路径表示未绑定（显式解绑），不与任何路径重叠
            Assert.AreEqual(EBindingPathOverlap.None, BindingPathOverlap.Compare(empty, "<Keyboard>/space"));
            Assert.AreEqual(EBindingPathOverlap.None, BindingPathOverlap.Compare("<Keyboard>/space", empty));
            Assert.IsFalse(BindingPathOverlap.Overlaps(empty, empty));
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
        public void Compare_ChildControlsOfSameParent_ReturnsNone()
        {
            Assert.AreEqual(EBindingPathOverlap.None, BindingPathOverlap.Compare("<Gamepad>/dpad/up", "<Gamepad>/dpad/down"));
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
        public void Compare_UnparseablePath_FallsBackToStringComparison()
        {
            // 带通配符的路径无法按布局比较：只有忽略大小写的字符串相等才算同一
            Assert.AreEqual(EBindingPathOverlap.Same, BindingPathOverlap.Compare("<Keyboard>/*", "<Keyboard>/*"));
            Assert.AreEqual(EBindingPathOverlap.None, BindingPathOverlap.Compare("<Keyboard>/*", "<Keyboard>/space"));
            Assert.IsNull(BindingPathOverlap.GetDeviceLayout("<Keyboard>/*"), "通配路径不给出设备布局");
        }

        [Test]
        public void GetDeviceLayout_ReturnsLowercasedLayoutName()
        {
            Assert.AreEqual("keyboard", BindingPathOverlap.GetDeviceLayout("<Keyboard>/space"));
            Assert.AreEqual("dualshockgamepad", BindingPathOverlap.GetDeviceLayout("<DualShockGamepad>/buttonSouth"));
            Assert.IsNull(BindingPathOverlap.GetDeviceLayout(null));
            Assert.IsNull(BindingPathOverlap.GetDeviceLayout(string.Empty));
        }

        [Test]
        public void MatchesDevice_AcceptsDerivedLayoutsInEitherDirection()
        {
            Assert.IsTrue(BindingPathOverlap.MatchesDevice("<DualShockGamepad>/buttonSouth", "Gamepad"), "派生设备上的路径属于通用布局");
            Assert.IsTrue(BindingPathOverlap.MatchesDevice("<Gamepad>/buttonSouth", "DualShockGamepad"), "通用路径也匹配派生布局");
            Assert.IsFalse(BindingPathOverlap.MatchesDevice("<Keyboard>/space", "Gamepad"));
            Assert.IsFalse(BindingPathOverlap.MatchesDevice(null, "Gamepad"));
            Assert.IsFalse(BindingPathOverlap.MatchesDevice("<Keyboard>/space", null));
        }

        [Test]
        public void IsConflict_SameAlways_NestedOnlyWhenEnabled()
        {
            Assert.IsTrue(BindingPathOverlap.IsConflict(EBindingPathOverlap.Same, false), "同一控件恒算冲突");
            Assert.IsTrue(BindingPathOverlap.IsConflict(EBindingPathOverlap.Same, true));
            Assert.IsFalse(BindingPathOverlap.IsConflict(EBindingPathOverlap.Nested, false), "父子控件缺省不判冲突");
            Assert.IsTrue(BindingPathOverlap.IsConflict(EBindingPathOverlap.Nested, true), "显式开启后父子控件算冲突");
            Assert.IsFalse(BindingPathOverlap.IsConflict(EBindingPathOverlap.None, true));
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

        [Test]
        public void FindConflict_TargetActionItself_IsExcluded()
        {
            var jump = _asset.FindAction("Player/Jump");

            Assert.AreEqual(-1, BindingPathOverlap.FindConflict(_asset, jump, "<Keyboard>/space", false, out _), "自身占用不构成冲突");
            Assert.AreEqual(-1, BindingPathOverlap.FindConflict(_asset, jump, "<Keyboard>/q", false, out _), "无占用不构成冲突");
        }

        [Test]
        public void FindConflict_OverriddenBinding_MatchesByEffectivePath()
        {
            _asset.FindAction("Player/Submit").ApplyBindingOverride(0, "<Keyboard>/q");
            var jump = _asset.FindAction("Player/Jump");

            int conflicted = BindingPathOverlap.FindConflict(_asset, jump, "<Keyboard>/q", false, out var conflictAction);

            Assert.AreEqual(0, conflicted, "覆写遮蔽到同控件的绑定同样构成冲突");
            Assert.AreEqual("Submit", conflictAction.name);
        }

        [Test]
        public void FindConflict_DerivedLayoutBinding_MatchesGeneralizedCandidate()
        {
            var roll = _asset.FindAction("Player/Roll");
            var jump = _asset.FindAction("Player/Jump");

            int conflicted = BindingPathOverlap.FindConflict(_asset, jump, "<Gamepad>/buttonSouth", false, out var conflictAction);

            Assert.AreEqual(0, conflicted, "派生布局书写的绑定与归一后的候选指向同一控件");
            Assert.AreSame(roll, conflictAction);
        }

        [Test]
        public void FindConflict_NestedControls_DefaultIgnored_EnabledByOption()
        {
            var map = _asset.actionMaps[0];
            map.AddAction("Aim", InputActionType.Value, "<Gamepad>/dpad");
            var submit = _asset.FindAction("Player/Submit");

            Assert.AreEqual(-1, BindingPathOverlap.FindConflict(_asset, submit, "<Gamepad>/dpad/up", false, out _),
                "缺省仅同一控件算冲突，父子控件不判冲突");
            int conflicted = BindingPathOverlap.FindConflict(_asset, submit, "<Gamepad>/dpad/up", true, out var conflictAction);
            Assert.AreEqual(0, conflicted, "显式开启父子冲突后定位到父控件绑定");
            Assert.AreEqual("Aim", conflictAction.name);
        }

        [Test]
        public void FindConflict_CandidateHitsCompositePart_LocatesCompositeAction()
        {
            var map = _asset.actionMaps[0];
            var move = map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s");

            int conflicted = BindingPathOverlap.FindConflict(_asset, _asset.FindAction("Player/Jump"), "<Keyboard>/w",
                false, out var conflictAction);

            Assert.AreEqual(1, conflicted, "冲突定位到 Up 部件绑定索引（复合根绑定不参与）");
            Assert.AreSame(move, conflictAction);
        }

        [Test]
        public void FindConflict_EmptyCandidate_ReturnsNoConflict()
        {
            Assert.AreEqual(-1, BindingPathOverlap.FindConflict(_asset, _asset.FindAction("Player/Jump"), string.Empty,
                false, out var conflictAction));
            Assert.IsNull(conflictAction);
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
