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
            _previousHandler = GameSettings.Internal_PeekHandler();
            GameSettings.Internal_UseHandler(_settings);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_asset);
            _asset = null;
            _move = null;
            GameSettings.Internal_UseHandler(_previousHandler);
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
        public void Save_WithoutOverrides_RemovesKey()
        {
            _asset.FindAction("Player/Jump").ApplyBindingOverride(0, "<Keyboard>/e");
            BindingOverrideStore.Save(_asset);
            _asset.RemoveAllBindingOverrides();

            BindingOverrideStore.Save(_asset);

            Assert.IsFalse(GameSettings.HasSetting(KEY), "已无覆写时不留设置键");
        }

        [Test]
        public void Save_NullAsset_DoesNotTouchSettings()
        {
            Assert.DoesNotThrow(() => BindingOverrideStore.Save(null));
            Assert.IsFalse(GameSettings.HasSetting(KEY));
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
        public void Load_StoredValueWinsOverInMemoryOverride_SameBinding()
        {
            // 同一绑定上内存覆写与存档不一致：存档是启动时的真相来源
            _asset.FindAction("Player/Jump").ApplyBindingOverride(0, "<Keyboard>/q");
            BindingOverrideStore.Save(_asset);
            _asset.FindAction("Player/Jump").ApplyBindingOverride(0, "<Keyboard>/z");

            BindingOverrideStore.Load(_asset);

            Assert.AreEqual("<Keyboard>/q", _asset.FindAction("Player/Jump").bindings[0].effectivePath, "读档后以存档值覆盖内存值");
        }

        [Test]
        public void Load_LeavesInMemoryOverrideOnOtherBindings()
        {
            // 读档按绑定逐条覆盖：存档未涉及的绑定上，内存里的覆写保持不动（不整体清空）
            _asset.FindAction("Player/Jump").ApplyBindingOverride(0, "<Keyboard>/q");
            BindingOverrideStore.Save(_asset);
            _move.ApplyBindingOverride(1, "<Keyboard>/i");

            BindingOverrideStore.Load(_asset);

            Assert.AreEqual("<Keyboard>/i", _move.bindings[1].effectivePath, "存档未涉及的绑定保持内存覆写");
            Assert.AreEqual("<Keyboard>/q", _asset.FindAction("Player/Jump").bindings[0].effectivePath);
        }

        [Test]
        public void Load_UnknownBindingId_IsIgnored()
        {
            _move.ApplyBindingOverride(1, "<Keyboard>/i");
            BindingOverrideStore.Save(_asset);
            // 资产改动后绑定 id 不再匹配：只告警跳过，不抛异常
            var rebuilt = ScriptableObject.CreateInstance<InputActionAsset>();
            try
            {
                var map = new InputActionMap("Player");
                map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
                rebuilt.AddActionMap(map);

                LogAssert.Expect(LogType.Warning, new Regex("Could not override binding"));
                Assert.DoesNotThrow(() => BindingOverrideStore.Load(rebuilt));
                Assert.AreEqual("<Keyboard>/space", rebuilt.FindAction("Player/Jump").bindings[0].effectivePath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rebuilt);
            }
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

        [Test]
        public void Load_JsonWithoutBindingsArray_IsTreatedAsNoOverrides()
        {
            // 形如合法 JSON 但缺 bindings 数组：引擎按「零条覆写」处理——不抛异常、不告警，也不算损坏存档
            GameSettings.SetString(KEY, "{}");
            _asset.FindAction("Player/Jump").ApplyBindingOverride(0, "<Keyboard>/q");

            Assert.IsTrue(BindingOverrideStore.Load(_asset), "合法的空覆写文档是有效存档");
            Assert.AreEqual("<Keyboard>/q", _asset.FindAction("Player/Jump").bindings[0].effectivePath, "零条覆写不改动现有覆写");
            Assert.IsTrue(GameSettings.HasSetting(KEY), "非损坏存档不清键");
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Load_WithoutStoredValue_ReturnsFalse()
        {
            Assert.IsFalse(BindingOverrideStore.Load(_asset), "无存档不做事");
            Assert.IsFalse(BindingOverrideStore.Load(null));
        }
    }
}
#endif
