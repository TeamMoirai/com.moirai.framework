#if ENABLE_INPUT_SYSTEM
using Kernel.GameSettings;
using Moirai.Atropos;
using Moirai.Atropos.Input;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Service.Input
{
    /// <summary>
    /// 复合绑定（WASD 类）重绑的门禁：部件定位覆写、部件快照回读、多个部件覆写的整体落盘与重启还原、重置清尾。
    /// </summary>
    /// <remarks>
    /// 动作显式 <c>expectedControlLayout="Vector2"</c> 贴合真实 WASD 配置（交互监听经 PlayMode 设备流承担， <br />
    /// 此处只断覆写状态与持久化）；设置存储换 RecordingSettingHandler 记数替身，不碰 persistentDataPath。
    /// </remarks>
    [TestFixture]
    public sealed class UnityInputSystemBackendRebindCompositeTests
    {
        private InputActionAsset _asset;
        private UnityInputSystemBackend _handler;
        private GameSettingStore _previousHandler;

        [SetUp]
        public void SetUp()
        {
            _asset = ScriptableObject.CreateInstance<InputActionAsset>();
            var playerMap = new InputActionMap("Player");
            var move = playerMap.AddAction("Move", InputActionType.Value,
                expectedControlLayout: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            playerMap.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            _asset.AddActionMap(playerMap);

            _handler = new UnityInputSystemBackend();
            _handler.m_InputActions = _asset;

            _previousHandler = GameSettings.Internal_PeekHandler();
            GameSettings.Internal_UseHandler(new RecordingSettingHandler());
            ((IServiceLifecycle)_handler).Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            ((IServiceLifecycle)_handler).Destroy();
            Object.DestroyImmediate(_asset);
            GameSettings.Internal_UseHandler(_previousHandler);
        }

        private static string StoredOverrides
        {
            get
            {
                Assert.IsTrue(GameSettings.HasSetting(GameConstant.Setting.INPUT_REBIND_OVERRIDES), "覆写应已整体落盘");
                return GameSettings.GetString(GameConstant.Setting.INPUT_REBIND_OVERRIDES);
            }
        }

        /// <summary>
        /// 模拟进程重启：真实重启后资产从磁盘重新反序列化（不带任何覆写），所以用重绑前克隆的干净资产，
        /// 而不是复用带着内存覆写的原实例。返回在新资产上完成装配的处理器。
        /// </summary>
        private UnityInputSystemBackend RestartOnCleanAsset(InputActionAsset cleanAsset)
        {
            ((IServiceLifecycle)_handler).Destroy();
            var restored = new UnityInputSystemBackend();
            restored.m_InputActions = cleanAsset;
            ((IServiceLifecycle)restored).Initialize();
            return restored;
        }

        [Test]
        public void ApplyBindingOverride_ByPartName_OverridesOnlyThatPart()
        {
            _handler.ApplyBindingOverride("Move", "Player", new InputBindingData("<Keyboard>/i", "Up"));

            var bindings = _asset.FindAction("Player/Move").bindings;
            Assert.AreEqual("<Keyboard>/i", bindings[1].effectivePath, "Up 部件换为新控件");
            Assert.AreEqual("<Keyboard>/w", bindings[1].path, "部件原始绑定不被篡改");
            Assert.AreEqual("<Keyboard>/s", bindings[2].effectivePath, "Down 部件不受影响");
            Assert.AreEqual("<Keyboard>/a", bindings[3].effectivePath, "Left 部件不受影响");
            Assert.AreEqual("<Keyboard>/d", bindings[4].effectivePath, "Right 部件不受影响");
        }

        [Test]
        public void TryGetBindingOverride_CompositePart_ReturnsPartSnapshot()
        {
            _handler.ApplyBindingOverride("Move", "Player", new InputBindingData("<Keyboard>/i", "Up"));

            Assert.IsTrue(_handler.TryGetBindingOverride("Move", "Player", out var data));
            Assert.AreEqual("<Keyboard>/i", data.Path);
            Assert.AreEqual("Up", data.PartName, "部件覆写带部件名回读");
        }

        [Test]
        public void ApplyBindingOverride_CompositePart_PersistsInOverrideStore()
        {
            _handler.ApplyBindingOverride("Move", "Player", new InputBindingData("<Keyboard>/i", "Up"));

            StringAssert.Contains("\"path\":\"<Keyboard>/i\"", StoredOverrides, "部件覆写以绑定 id 入档");
        }

        [Test]
        public void Restart_RestoresCompositePartOverride_FromPersistedStore()
        {
            InputActionAsset cleanAsset = UnityEngine.Object.Instantiate(_asset);
            try
            {
                _handler.ApplyBindingOverride("Move", "Player", new InputBindingData("<Keyboard>/i", "Up"));
                _handler = RestartOnCleanAsset(cleanAsset);

                var bindings = cleanAsset.FindAction("Player/Move").bindings;
                Assert.AreEqual("<Keyboard>/i", bindings[1].effectivePath, "重启后按部件恢复覆写");
                Assert.AreEqual("<Keyboard>/s", bindings[2].effectivePath, "其余部件保持默认");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cleanAsset);
            }
        }

        [Test]
        public void Restart_RestoresAllReboundCompositeParts()
        {
            // B2：按动作单键持久化会让后写的部件覆盖先写的，重启只剩最后一个
            InputActionAsset cleanAsset = UnityEngine.Object.Instantiate(_asset);
            try
            {
                _handler.ApplyBindingOverride("Move", "Player", new InputBindingData("<Keyboard>/i", "Up"));
                _handler.ApplyBindingOverride("Move", "Player", new InputBindingData("<Keyboard>/k", "Down"));
                _handler = RestartOnCleanAsset(cleanAsset);

                var bindings = cleanAsset.FindAction("Player/Move").bindings;
                Assert.AreEqual("<Keyboard>/i", bindings[1].effectivePath, "重启后 Up 部件覆写保留");
                Assert.AreEqual("<Keyboard>/k", bindings[2].effectivePath, "重启后 Down 部件覆写保留");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cleanAsset);
            }
        }

        [Test]
        public void ResetBinding_ClearsAllCompositeParts()
        {
            _handler.ApplyBindingOverride("Move", "Player", new InputBindingData("<Keyboard>/i", "Up"));
            _handler.ApplyBindingOverride("Move", "Player", new InputBindingData("<Keyboard>/k", "Down"));

            _handler.ResetBinding("Move", "Player");

            var bindings = _asset.FindAction("Player/Move").bindings;
            Assert.AreEqual("<Keyboard>/w", bindings[1].effectivePath, "Up 回落默认");
            Assert.AreEqual("<Keyboard>/s", bindings[2].effectivePath, "Down 回落默认");
            Assert.IsFalse(GameSettings.HasSetting(GameConstant.Setting.INPUT_REBIND_OVERRIDES), "已无覆写时持久化键同步清除");
        }
    }
}
#endif
