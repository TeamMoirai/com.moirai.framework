#if ENABLE_INPUT_SYSTEM
using System.Text.RegularExpressions;
using Kernel.GameSettings;
using Moirai.Atropos;
using Moirai.Atropos.Input;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Service.Input
{
    /// <summary>
    /// 绑定覆写持久化（<see cref="BindingOverrideStore"/>）单元测试：单键原生 JSON 往返、复合部件全量还原、
    /// 显式解绑入档、损坏存档告警清键。
    /// </summary>
    /// <remarks>设置存储换 RecordingSettingHandler 记数替身，用例不碰 persistentDataPath。</remarks>
    [TestFixture]
    public sealed class BindingOverrideStoreTests
    {
        private const string KEY = GameConstant.Setting.INPUT_REBIND_OVERRIDES;

        private InputActionAsset _asset;
        private InputAction _move;
        private RecordingSettingHandler _settings;
        private GameSettingStore _previousHandler;

        [SetUp]
        public void SetUp()
        {
            _asset = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = new InputActionMap("Player");
            _move = map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s");
            map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            _asset.AddActionMap(map);

            _settings = new RecordingSettingHandler();
            _previousHandler = GameSettings.Internal_PeekBackend();
            GameSettings.Internal_UseBackend(_settings);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_asset);
            _asset = null;
            _move = null;
            GameSettings.Internal_UseBackend(_previousHandler);
        }

        [Test]
        public void Save_WithOverrides_StoresJsonUnderSingleKey()
        {
            _asset.FindAction("Player/Jump").ApplyBindingOverride(0, "<Keyboard>/e");

            BindingOverrideStore.Save(_asset);

            Assert.IsTrue(_settings.TryGetStored(KEY, out string json), "覆写落到单个设置键");
            StringAssert.Contains("\"path\":\"<Keyboard>/e\"", json);
        }

        [Test]
        public void Load_RoundTrips_AllReboundCompositeParts()
        {
            // B2：多个部件的覆写必须全量往返，不能只剩最后一个
            _move.ApplyBindingOverride(1, "<Keyboard>/i");
            _move.ApplyBindingOverride(2, "<Keyboard>/k");
            BindingOverrideStore.Save(_asset);
            _asset.RemoveAllBindingOverrides();

            Assert.IsTrue(BindingOverrideStore.Load(_asset));

            Assert.AreEqual("<Keyboard>/i", _move.bindings[1].effectivePath, "Up 部件覆写还原");
            Assert.AreEqual("<Keyboard>/k", _move.bindings[2].effectivePath, "Down 部件覆写还原");
        }

        [Test]
        public void Load_RoundTrips_ExplicitUnbind()
        {
            // 冲突处置里的显式解绑是空串覆写，必须随整体入档才能在重启后保持
            _asset.FindAction("Player/Jump").ApplyBindingOverride(0, string.Empty);
            BindingOverrideStore.Save(_asset);
            _asset.RemoveAllBindingOverrides();
            Assert.AreEqual("<Keyboard>/space", _asset.FindAction("Player/Jump").bindings[0].effectivePath, "前置：清掉覆写后回到默认");

            BindingOverrideStore.Load(_asset);

            Assert.AreEqual(string.Empty, _asset.FindAction("Player/Jump").bindings[0].effectivePath, "重启后显式解绑保留");
        }

        [Test]
        public void Load_CorruptJson_WarnsAndClearsKey()
        {
            GameSettings.SetString(KEY, "not-json");

            LogAssert.Expect(LogType.Warning, new Regex("corrupted"));
            bool applied = BindingOverrideStore.Load(_asset);

            Assert.IsFalse(applied, "损坏存档不视为有效应用");
            Assert.IsFalse(GameSettings.HasSetting(KEY), "损坏的键被清除，避免每次启动重复告警");
        }

    }
}
#endif
