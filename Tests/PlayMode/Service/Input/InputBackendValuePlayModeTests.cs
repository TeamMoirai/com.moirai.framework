#if ENABLE_INPUT_SYSTEM
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using MAtropos = Moirai.Atropos;
using Inp = Moirai.Atropos.Input;

namespace Service.Input
{
    /// <summary>
    /// Input System 活跃设备流下的类型不匹配与负缓存门禁：配错读取类型不得打穿帧循环，且只告警一次后稳定降级。
    /// </summary>
    [TestFixture]
    public sealed class InputBackendValuePlayModeTests : InputTestFixture
    {
        private InputActionAsset _asset;
        private Inp.UnityInputSystemBackend _handler;
        private Keyboard _keyboard;
        private readonly List<string> _warnings = new List<string>();

        public override void Setup()
        {
            base.Setup();
            _asset = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = new InputActionMap("Player");
            var move = map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            map.AddAction("Throttle", InputActionType.Value, "<Keyboard>/t", expectedControlLayout: "Axis");
            _asset.AddActionMap(map);

            _handler = new Inp.UnityInputSystemBackend { m_InputActions = _asset };
            _keyboard = InputSystem.AddDevice<Keyboard>();
            ((MAtropos.IServiceLifecycle)_handler).Initialize();

            _warnings.Clear();
            MAtropos.LogUtility.onMessageLogged += OnMessageLogged;
        }

        public override void TearDown()
        {
            MAtropos.LogUtility.onMessageLogged -= OnMessageLogged;
            ((MAtropos.IServiceLifecycle)_handler).Destroy();
            Object.DestroyImmediate(_asset);
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator GetFloat_Vector2ActionPressed_ReturnsZeroAndCachesMismatch()
        {
            Press(_keyboard.wKey);
            yield return null;

            float value = 0f;
            Assert.DoesNotThrow(() => value = _handler.GetFloat("Move", "Player"),
                "Vector2 动作活跃期间误用 GetFloat 不得抛出未处理的 InvalidOperationException");
            Assert.AreEqual(0f, value);

            value = 1f;
            Assert.DoesNotThrow(() => value = _handler.GetFloat("Move", "Player"), "负缓存后重复读取同样安全");
            Assert.AreEqual(0f, value);
            Assert.AreEqual(1, CountMismatchWarnings(), "同一动作同一读取类型的不匹配告警只发一次");

            Release(_keyboard.wKey);
            yield return null;
        }

        [UnityTest]
        public IEnumerator GetVector2_FloatActionPressed_ReturnsZeroAndCachesMismatch()
        {
            Press(_keyboard.tKey);
            yield return null;

            Vector2 value = default;
            Assert.DoesNotThrow(() => value = _handler.GetVector2("Throttle", "Player"),
                "float 动作活跃期间误用 GetVector2 必须按契约降级为 Vector2.zero");
            Assert.AreEqual(Vector2.zero, value);

            value = Vector2.one;
            Assert.DoesNotThrow(() => value = _handler.GetVector2("Throttle", "Player"));
            Assert.AreEqual(Vector2.zero, value);
            Assert.AreEqual(1, CountMismatchWarnings(), "同一动作同一读取类型的不匹配告警只发一次");

            Release(_keyboard.tKey);
            yield return null;
        }

        private void OnMessageLogged(MAtropos.LogSink.ELogLevel level, string message, System.Exception exception)
        {
            if (level == MAtropos.LogSink.ELogLevel.Warning || level == MAtropos.LogSink.ELogLevel.Error)
                _warnings.Add(message);
        }

        private int CountMismatchWarnings()
        {
            int count = 0;
            for (int i = 0; i < _warnings.Count; i++)
            {
                if (_warnings[i] != null && _warnings[i].Contains("value type is not compatible")) count++;
            }
            return count;
        }
    }
}
#endif
