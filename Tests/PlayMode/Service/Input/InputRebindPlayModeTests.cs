#if ENABLE_INPUT_SYSTEM
using System.Collections;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Input;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.TestTools;

namespace Service.Input
{
    /// <summary>
    /// 交互式重绑的真实设备流门禁：InputTestFixture 注入键盘与手柄并驱动按键事件， <br />
    /// 断言 Applied / Cancelled / Conflict 各终态的落绑、持久化、落点选择与冲突处置。
    /// </summary>
    /// <remarks>
    /// 覆写状态与结果快照按终态断言；设置存储换内存替身。 <br />
    /// 等待一律经带超时的完成轮询（覆盖 OnMatchWaitForAnother 的完成延迟），不使用固定等待窗口。
    /// </remarks>
    [TestFixture]
    public sealed class InputRebindPlayModeTests : InputTestFixture
    {
        private const string OVERRIDES_KEY = GameConstant.Setting.INPUT_REBIND_OVERRIDES;
        private const float COMPLETION_TIMEOUT_SECONDS = 2f;
        private const string TEST_AXIS_LAYOUT = "MoiraiTestAxis";

        private InputActionAsset _asset;
        private InputActionAsset _cleanAsset;
        private UnityInputSystemBackend _handler;
        private GameSettingStore _previousHandler;
        private InMemorySettingHandler _settings;
        private Keyboard _keyboard;
        private Gamepad _gamepad;
        private TestAxisDevice _axisDevice;

        public override void Setup()
        {
            base.Setup();

            InputSystem.RegisterLayout<TestAxisDevice>(TEST_AXIS_LAYOUT);

            _asset = ScriptableObject.CreateInstance<InputActionAsset>();
            var playerMap = new InputActionMap("Player");
            // bindings: [0] 键盘、[1] 手柄
            var jump = playerMap.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            jump.AddBinding("<Gamepad>/buttonSouth");
            var move = playerMap.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            // 测试轴设备 2DVector 复合：bindings [0] 复合根、[1] Up、[2] Down
            var aim = playerMap.AddAction("Aim", InputActionType.Value, expectedControlLayout: "Vector2");
            aim.AddCompositeBinding("2DVector")
                .With("Up", "<" + TEST_AXIS_LAYOUT + ">/axis")
                .With("Down", "<Gamepad>/rightStick/down");
            var uiMap = new InputActionMap("UI");
            uiMap.AddAction("Submit", InputActionType.Button, "<Keyboard>/enter");
            _asset.AddActionMap(playerMap);
            _asset.AddActionMap(uiMap);

            _handler = new UnityInputSystemBackend();
            _handler.m_InputActions = _asset;

            _previousHandler = GameSettings.Internal_PeekBackend();
            _settings = new InMemorySettingHandler();
            GameSettings.Internal_UseBackend(_settings);

            _keyboard = InputSystem.AddDevice<Keyboard>();
            _gamepad = InputSystem.AddDevice<Gamepad>();
            _axisDevice = InputSystem.AddDevice<TestAxisDevice>();
            ((IServiceLifecycle)_handler).Initialize();
        }

        public override void TearDown()
        {
            ((IServiceLifecycle)_handler).Destroy();
            Object.DestroyImmediate(_asset);
            if (_cleanAsset != null) Object.DestroyImmediate(_cleanAsset);
            _cleanAsset = null;
            if (_axisDevice != null)
            {
                InputSystem.RemoveDevice(_axisDevice);
                _axisDevice = null;
            }
            InputSystem.RemoveLayout(TEST_AXIS_LAYOUT);
            GameSettings.Internal_UseBackend(_previousHandler);
            base.TearDown();
        }

        /// <summary>
        /// 带超时的完成轮询：完成或超时即返回，由调用方断言任务状态。
        /// </summary>
        private static IEnumerator WaitForCompletion(UniTask<InputRebindResult> task,
            float timeoutSeconds = COMPLETION_TIMEOUT_SECONDS)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (task.Status == UniTaskStatus.Pending && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
        }

        private InputRebindResult Complete(UniTask<InputRebindResult> task, string context = null)
        {
            Assert.AreEqual(UniTaskStatus.Succeeded, task.Status, $"{context ?? "重绑"}监听应在等待窗口内完成");
            return task.GetAwaiter().GetResult();
        }

        private static InputRebindOptions Options(ERebindConflictPolicy policy) => new InputRebindOptions
        {
            ConflictPolicy = policy,
        };

        /// <summary>
        /// 模拟进程重启前的准备：真实重启后资产从磁盘重新反序列化（不带任何覆写）， <br />
        /// 所以在产生任何覆写之前克隆一份干净资产，供 <see cref="RestartHandler"/> 接替原实例。
        /// </summary>
        private void PrepareCleanAssetForRestart()
        {
            Assert.IsNull(_cleanAsset, "每个用例只准备一次重启");
            _cleanAsset = Object.Instantiate(_asset);
        }

        /// <summary>
        /// 模拟进程重启：销毁带内存覆写的原资产，换成预先克隆的干净资产并重新装配处理器。 <br />
        /// 重启前的动作引用随之失效，断言需重新从 <c>_asset</c> 取动作。
        /// </summary>
        private void RestartHandler()
        {
            Assert.IsNotNull(_cleanAsset, "须先调用 PrepareCleanAssetForRestart");
            ((IServiceLifecycle)_handler).Destroy();
            Object.DestroyImmediate(_asset);
            _asset = _cleanAsset;
            _cleanAsset = null;
            var restored = new UnityInputSystemBackend();
            restored.m_InputActions = _asset;
            _handler = restored;
            ((IServiceLifecycle)_handler).Initialize();
        }

        [UnityTest]
        public IEnumerator RebindAsync_PressNewKey_CompletesApplied()
        {
            var jump = _asset.FindAction("Player/Jump");
            UniTask<InputRebindResult> task = _handler.RebindAsync("Jump", "Player",
                InputRebindOptions.Default, System.Threading.CancellationToken.None);
            Assert.IsFalse(jump.enabled, "监听期动作禁用");

            Press(_keyboard.eKey);
            yield return WaitForCompletion(task);

            InputRebindResult result = Complete(task);
            Assert.AreEqual(ERebindOutcome.Applied, result.Outcome);
            Assert.AreEqual("<Keyboard>/e", result.BindingPath);
            Assert.AreEqual("<Keyboard>/e", jump.bindings[0].effectivePath, "生效路径换为新控件");
            Assert.AreEqual("<Keyboard>/space", jump.bindings[0].path, "资产原始绑定不被篡改");
            Assert.IsTrue(jump.enabled, "监听结束按压制态恢复启用");

            Assert.IsTrue(_settings.TryGetStored(OVERRIDES_KEY, out string stored), "落绑即持久化");
            StringAssert.Contains("\"path\":\"<Keyboard>/e\"", stored);
        }

        [UnityTest]
        public IEnumerator RebindAsync_ConflictingControl_OverridePolicy_StealsControl()
        {
            var submit = _asset.FindAction("UI/Submit");
            var jump = _asset.FindAction("Player/Jump");
            UniTask<InputRebindResult> task = _handler.RebindAsync("Submit", "UI",
                Options(ERebindConflictPolicy.Override), System.Threading.CancellationToken.None);

            Press(_keyboard.spaceKey);
            yield return WaitForCompletion(task);

            InputRebindResult result = Complete(task);
            Assert.AreEqual(ERebindOutcome.Applied, result.Outcome);
            Assert.AreEqual("<Keyboard>/space", submit.bindings[0].effectivePath, "新绑定落到目标动作");
            Assert.AreEqual(string.Empty, jump.bindings[0].effectivePath, "原占用绑定被显式解绑（指回原控件则解绑而非回落）");
            Assert.AreEqual("Player/Jump", result.ConflictedAction, "结果指出被抢占的动作");
        }

        // 协程无法携带 out 参数：最后一段重绑的终态经字段带出
        private InputRebindResult _lastResult;

        /// <summary>
        /// 测试用最小轴设备：顶层 Axis 控件（无合成子控件），用于验证复合部件期望类型为 Axis 时的候选匹配。
        /// </summary>
        private sealed class TestAxisDevice : InputDevice
        {
            [InputControl(layout = "Axis")]
            public AxisControl axis { get; private set; }

            [InputControl(layout = "Axis")]
            public AxisControl otherAxis { get; private set; }

            protected override void FinishSetup()
            {
                base.FinishSetup();
                axis = GetChildControl<AxisControl>("axis");
                otherAxis = GetChildControl<AxisControl>("otherAxis");
            }
        }

        /// <summary>
        /// 单部件交互重绑：发起监听 → 按指定键 → 等待完成并把终态写入 <see cref="_lastResult"/>。
        /// </summary>
        private IEnumerator RebindPartAndPress(string partName, ButtonControl control)
        {
            UniTask<InputRebindResult> task = _handler.RebindAsync("Move", "Player",
                new InputRebindOptions { ConflictPolicy = ERebindConflictPolicy.Fail, PartName = partName },
                System.Threading.CancellationToken.None);

            Press(control);
            yield return WaitForCompletion(task);

            _lastResult = Complete(task, $"{partName} 部件");
        }

        /// <summary>
        /// 内存设置替身：只记键值不落盘，供 PlayMode 装配验证持久化写入路径。
        /// </summary>
        private sealed class InMemorySettingHandler : GameSettingStore
        {
            private readonly Dictionary<string, string> _values = new Dictionary<string, string>();

            internal bool TryGetStored(string key, out string value) => _values.TryGetValue(key, out value);

            public override int Count => _values.Count;
            public override bool Load() => true;
            public override bool Save() => true;
            public override string[] GetAllSettingNames() => new List<string>(_values.Keys).ToArray();
            public override void GetAllSettingNames(List<string> results)
            {
                results.Clear();
                results.AddRange(_values.Keys);
            }
            public override bool HasSetting(string settingName) => _values.ContainsKey(settingName);
            public override bool RemoveSetting(string settingName) => _values.Remove(settingName);
            public override void RemoveAllSettings() => _values.Clear();
            public override bool GetBool(string settingName) => int.Parse(Fetch(settingName)) != 0;
            public override bool GetBool(string settingName, bool defaultValue) =>
                _values.TryGetValue(settingName, out string value) ? int.Parse(value) != 0 : defaultValue;
            public override void SetBool(string settingName, bool value) => _values[settingName] = value ? "1" : "0";
            public override int GetInt(string settingName) => int.Parse(Fetch(settingName));
            public override int GetInt(string settingName, int defaultValue) =>
                _values.TryGetValue(settingName, out string value) ? int.Parse(value) : defaultValue;
            public override void SetInt(string settingName, int value) => _values[settingName] = value.ToString();
            public override float GetFloat(string settingName) => float.Parse(Fetch(settingName));
            public override float GetFloat(string settingName, float defaultValue) =>
                _values.TryGetValue(settingName, out string value) ? float.Parse(value) : defaultValue;
            public override void SetFloat(string settingName, float value) => _values[settingName] = value.ToString();
            public override string GetString(string settingName) => Fetch(settingName);
            public override string GetString(string settingName, string defaultValue) =>
                _values.TryGetValue(settingName, out string value) ? value : defaultValue;
            public override void SetString(string settingName, string value) => _values[settingName] = value;

            private string Fetch(string settingName) => _values[settingName];
        }
    }
}
#endif
