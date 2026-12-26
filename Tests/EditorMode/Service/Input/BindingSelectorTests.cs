#if ENABLE_INPUT_SYSTEM
using Moirai.Atropos.Input;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Service.Input
{
    /// <summary>
    /// 重绑 / 覆写落点选择（<see cref="BindingSelector"/>）单元测试：部件定位、按设备类别选绑定、控制方案分组回退与宽松 / 严格两种口径。
    /// </summary>
    /// <remarks>代码构造 InputActionAsset，不依赖已连接设备。</remarks>
    [TestFixture]
    public sealed class BindingSelectorTests
    {
        private InputActionAsset _asset;
        private InputActionMap _map;

        [SetUp]
        public void SetUp()
        {
            _asset = ScriptableObject.CreateInstance<InputActionAsset>();
            _map = new InputActionMap("Player");
            _asset.AddActionMap(_map);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_asset);
            _asset = null;
            _map = null;
        }

        private InputAction AddDualDeviceAction()
        {
            // bindings: [0] 键盘、[1] 手柄（AddAction 只接一条绑定，第二根字符串实参会被当成 interactions）
            var fire = _map.AddAction("Fire", InputActionType.Button, "<Keyboard>/f");
            fire.AddBinding("<Gamepad>/buttonNorth");
            return fire;
        }

        private InputAction AddCompositeAction(bool withGamepadParts = false)
        {
            // bindings: [0] 复合根、[1] Up、[2] Down（键盘）；带手柄部件时追加 [3] 复合根、[4] Up、[5] Down（手柄）
            var move = _map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s");
            if (withGamepadParts)
            {
                move.AddCompositeBinding("2DVector")
                    .With("Up", "<Gamepad>/leftStick/up")
                    .With("Down", "<Gamepad>/leftStick/down");
            }
            return move;
        }

        [Test]
        public void FindFirstPlain_SkipsCompositeRootAndParts()
        {
            var move = AddCompositeAction();
            var fire = AddDualDeviceAction();

            Assert.AreEqual(0, BindingSelector.FindFirstPlain(fire), "普通动作取首条普通绑定");
            Assert.AreEqual(-1, BindingSelector.FindFirstPlain(move), "纯复合动作没有普通绑定");
        }

        [Test]
        public void ResolveForPath_KeyboardPath_PicksKeyboardBinding()
        {
            var fire = AddDualDeviceAction();

            Assert.AreEqual(0, BindingSelector.ResolveForPath(fire, "<Keyboard>/g", null));
        }

        [Test]
        public void ResolveForPath_GamepadPath_PicksGamepadBinding()
        {
            var fire = AddDualDeviceAction();

            Assert.AreEqual(1, BindingSelector.ResolveForPath(fire, "<Gamepad>/buttonSouth", null), "手柄路径落到手柄绑定，不改键盘绑定");
        }

        [Test]
        public void ResolveForPath_DerivedLayoutPath_PicksGenericBinding()
        {
            var fire = AddDualDeviceAction();

            Assert.AreEqual(1, BindingSelector.ResolveForPath(fire, "<DualShockGamepad>/buttonSouth", null), "派生布局路径仍归到手柄绑定");
        }

        [Test]
        public void ResolveForPath_FollowsEffectivePath_AfterOverride()
        {
            // 键盘绑定此前被改到手柄控件：手柄路径应落到这条「当前实际承担手柄输入」的绑定
            var fire = AddDualDeviceAction();
            fire.ApplyBindingOverride(0, "<Gamepad>/leftTrigger");

            Assert.AreEqual(0, BindingSelector.ResolveForPath(fire, "<Gamepad>/rightTrigger", null));
        }

        [Test]
        public void ResolveForPath_PartName_PicksThatPart()
        {
            var move = AddCompositeAction();

            Assert.AreEqual(2, BindingSelector.ResolveForPath(move, "<Keyboard>/k", "Down"));
        }

        [Test]
        public void ResolveForPath_UnknownPartName_ReturnsMinusOne()
        {
            var move = AddCompositeAction();

            Assert.AreEqual(-1, BindingSelector.ResolveForPath(move, "<Keyboard>/k", "Diagonal"));
        }

        [Test]
        public void ResolveForPath_UnknownDevice_FallsBackToFirstPlain()
        {
            // 显式覆写保持宽松口径：动作上没有该设备的绑定时仍落到首条普通绑定
            var fire = AddDualDeviceAction();

            Assert.AreEqual(0, BindingSelector.ResolveForPath(fire, "<Joystick>/trigger", null));
        }

        [Test]
        public void ResolveForPath_SchemeOnlyBinding_MatchesByControlSchemeDevice()
        {
            // 绑定不写设备布局、只靠控制方案分组限定设备：按方案的设备表判定
            _asset.AddControlScheme(new InputControlScheme("Joystick").WithRequiredDevice("<Joystick>"));
            _asset.AddControlScheme(new InputControlScheme("Keyboard").WithRequiredDevice("<Keyboard>"));
            var fire = _map.AddAction("Drive", InputActionType.Button, "<Keyboard>/f");
            fire.AddBinding("/trigger").WithGroup("Joystick");

            Assert.AreEqual(1, BindingSelector.ResolveForPath(fire, "<Joystick>/trigger", null));
            Assert.AreEqual(0, BindingSelector.ResolveForPath(fire, "<Keyboard>/g", null));
        }

        [Test]
        public void ResolveForRebind_FollowsCandidateDevice()
        {
            var fire = AddDualDeviceAction();

            Assert.AreEqual(0, BindingSelector.ResolveForRebind(fire, null, null, "<Keyboard>/g"), "键盘候选落键盘绑定");
            Assert.AreEqual(1, BindingSelector.ResolveForRebind(fire, null, null, "<Gamepad>/buttonSouth"), "手柄候选落手柄绑定");
        }

        [Test]
        public void ResolveForRebind_ExplicitDevice_TakesPrecedence()
        {
            var fire = AddDualDeviceAction();

            Assert.AreEqual(1, BindingSelector.ResolveForRebind(fire, null, "Gamepad", "<Keyboard>/g"));
        }

        [Test]
        public void ResolveForRebind_UnsupportedCandidateDevice_ReturnsMinusOne()
        {
            // 交互重绑不回落：候选设备在该动作上没有绑定时不得改掉别的设备的绑定
            var fire = AddDualDeviceAction();

            Assert.AreEqual(-1, BindingSelector.ResolveForRebind(fire, null, null, "<Joystick>/trigger"));
        }

        [Test]
        public void ResolveForRebind_PartWithMultipleDevices_PicksPartOfCandidateDevice()
        {
            var move = AddCompositeAction(withGamepadParts: true);

            Assert.AreEqual(1, BindingSelector.ResolveForRebind(move, "Up", null, "<Keyboard>/i"), "键盘候选落键盘部件");
            Assert.AreEqual(4, BindingSelector.ResolveForRebind(move, "Up", null, "<Gamepad>/buttonNorth"), "手柄候选落手柄部件");
            Assert.AreEqual(-1, BindingSelector.ResolveForRebind(move, "Up", null, "<Joystick>/trigger"), "设备上没有该部件时不回落");
        }

        [Test]
        public void FindPart_WithoutDevice_PicksFirstNameMatch()
        {
            var move = AddCompositeAction(withGamepadParts: true);

            Assert.AreEqual(1, BindingSelector.FindPart(move, "Up", null));
            Assert.AreEqual(-1, BindingSelector.FindPart(move, "Diagonal", null));
        }

        [Test]
        public void FindPlainByDevice_UnknownDevice_ReturnsMinusOne()
        {
            var fire = AddDualDeviceAction();

            Assert.AreEqual(-1, BindingSelector.FindPlainByDevice(fire, "Joystick"));
            Assert.AreEqual(-1, BindingSelector.FindPlainByDevice(fire, null));
        }

        [Test]
        public void ResolveForPath_ExactDevicePreferredOverInheritedLayout()
        {
            // <Mouse> 继承 <Pointer>：泛化布局绑定排在前面时，精确布局的绑定仍优先
            var fire = _map.AddAction("Fire", InputActionType.Button, "<Pointer>/press");
            fire.AddBinding("<Mouse>/leftButton");

            Assert.AreEqual(1, BindingSelector.ResolveForPath(fire, "<Mouse>/leftButton", null),
                "鼠标路径优先落精确布局绑定，不改泛化指针绑定");
            Assert.AreEqual(0, BindingSelector.FindPlainByDevice(fire, "Pointer"), "Pointer 限定仍落泛化指针绑定");
        }

        [Test]
        public void ResolveForRebind_ExplicitDeviceWithWhitespace_IsTrimmed()
        {
            var fire = AddDualDeviceAction();

            Assert.AreEqual(1, BindingSelector.ResolveForRebind(fire, null, " Gamepad ", "<Keyboard>/g"),
                "显式设备名首尾空白不影响落点选择");
        }

        [Test]
        public void FindPart_ExplicitDeviceWithWhitespace_IsTrimmed()
        {
            var move = AddCompositeAction(withGamepadParts: true);

            Assert.AreEqual(4, BindingSelector.FindPart(move, "Up", " Gamepad "), "部件定位同样去空白后匹配");
        }
    }
}
#endif
