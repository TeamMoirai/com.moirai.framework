#if ENABLE_INPUT_SYSTEM
using Kernel.GameSettings;
using Moirai.Atropos.Input;
using GameSettings = Moirai.Atropos.GameSettings;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Service.Input
{
    /// <summary>
    /// <see cref="UnityInputSystemBackend"/> 压制门控测试：代码内构造 InputActionAsset（Player/UI 双 Map），验证上下文 Map 随压制态整体启停、 <br />
    /// 自定义资产启用所有权与查询降级语义。
    /// </summary>
    /// <remarks>纯状态断言（Map/Asset enabled），不模拟设备输入。</remarks>
    [TestFixture]
    public sealed class UnityInputSystemBackendSuppressionTests
    {
        private InputActionAsset _asset;
        private InputActionMap _playerMap;
        private InputActionMap _uiMap;
        private UnityInputSystemBackend _handler;

        [SetUp]
        public void SetUp()
        {
            _asset = ScriptableObject.CreateInstance<InputActionAsset>();
            _playerMap = new InputActionMap("Player");
            _playerMap.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            _uiMap = new InputActionMap("UI");
            _uiMap.AddAction("Submit", InputActionType.Button, "<Keyboard>/enter");
            _asset.AddActionMap(_playerMap);
            _asset.AddActionMap(_uiMap);

            _handler = new UnityInputSystemBackend();
            _handler.m_InputActions = _asset;

            ((Moirai.Atropos.IServiceLifecycle)_handler).Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            ((Moirai.Atropos.IServiceLifecycle)_handler).Destroy();
            Object.DestroyImmediate(_asset);
        }

        [Test]
        public void Init_EnablesCustomAsset_AndAllMapsEnabled()
        {
            Assert.IsTrue(_asset.enabled, "自定义资产应由处理器接管启用");
            Assert.IsTrue(_playerMap.enabled);
            Assert.IsTrue(_uiMap.enabled);
        }

        [Test]
        public void Disabled_SuppressesAllContextMaps()
        {
            _handler.Enabled = false;

            Assert.IsFalse(_playerMap.enabled);
            Assert.IsFalse(_uiMap.enabled);
            Assert.IsFalse(_handler.GetBool("Jump", "Player"), "全局硬门控：动作查询应降级");

            _handler.Enabled = true;

            Assert.IsTrue(_playerMap.enabled);
            Assert.IsTrue(_uiMap.enabled);
        }

        [Test]
        public void Lock_SuppressesPlayerMapOnly()
        {
            _handler.LockPlayerController = true;

            Assert.IsFalse(_playerMap.enabled, "玩家压制应禁用玩家 Map");
            Assert.IsTrue(_uiMap.enabled, "UI Map 不应受玩家压制影响");

            _handler.LockPlayerController = false;

            Assert.IsTrue(_playerMap.enabled);
        }

        [Test]
        public void UIModal_SuppressesPlayerMapOnly()
        {
            _handler.SetUIModal(true);

            Assert.IsFalse(_playerMap.enabled, "模态打开应断开玩家 Map");
            Assert.IsTrue(_uiMap.enabled, "模态自身热键依赖 UI Map 保持可用");

            _handler.SetUIModal(false);

            Assert.IsTrue(_playerMap.enabled);
        }

        [Test]
        public void PreventUI_SuppressesUIMapOnly()
        {
            _handler.PreventInteractionUI = true;

            Assert.IsFalse(_uiMap.enabled, "UI 压制应禁用 UI Map");
            Assert.IsTrue(_playerMap.enabled, "玩家 Map 不应受 UI 压制影响");

            _handler.PreventInteractionUI = false;

            Assert.IsTrue(_uiMap.enabled);
        }

        [Test]
        public void FocusLoss_SuppressesAllContextMaps_RegainRestores()
        {
            try
            {
                Moirai.Atropos.GameApp.InvokeApplicationFocus(false);

                Assert.IsFalse(_playerMap.enabled, "失焦应断开玩家 Map");
                Assert.IsFalse(_uiMap.enabled, "失焦应断开 UI Map");
                Assert.IsFalse(_handler.GetBool("Jump", "Player"), "失焦期间动作查询应降级");
                Assert.IsTrue(_handler.Enabled, "失焦不改写显式启用位");

                Moirai.Atropos.GameApp.InvokeApplicationFocus(true);
            }
            finally
            {
                // 焦点广播是全局的：回焦，避免把失焦状态泄漏给其他仍存活的后端
                Moirai.Atropos.GameApp.InvokeApplicationFocus(true);
            }

            Assert.IsTrue(_playerMap.enabled, "回焦应恢复玩家 Map");
            Assert.IsTrue(_uiMap.enabled, "回焦应恢复 UI Map");
        }

        [Test]
        public void OverlappingSuppression_PlayerMapStaysDisabledUntilAllCleared()
        {
            _handler.LockPlayerController = true;
            _handler.SetUIModal(true);

            _handler.LockPlayerController = false;
            Assert.IsFalse(_playerMap.enabled, "模态仍在，玩家 Map 应保持禁用");

            _handler.SetUIModal(false);
            Assert.IsTrue(_playerMap.enabled, "压制全部解除后玩家 Map 应恢复");
        }

        [Test]
        public void Shutdown_DisablesOwnedAsset()
        {
            ((Moirai.Atropos.IServiceLifecycle)_handler).Destroy();

            Assert.IsFalse(_asset.enabled, "由处理器启用的自定义资产应在关闭时对称禁用");

            // TearDown 幂等：重复 Shutdown 不应再触碰资产
            ((Moirai.Atropos.IServiceLifecycle)_handler).Destroy();
        }

        [Test]
        public void FullNameQuery_FirstResolution_EnablesAction()
        {
            _playerMap.Disable();
            Assert.IsFalse(_playerMap.enabled);

            _handler.GetBool("Player/Jump");

            var jump = _asset.FindAction("Player/Jump");
            Assert.IsTrue(jump.enabled, "全名查询键首次解析时启用动作");
            jump.Disable();
            _handler.GetBool("Player/Jump");
            Assert.IsFalse(jump.enabled, "同一查询键缓存命中不重新启用动作");
            _handler.GetBool("Jump");
            Assert.IsTrue(jump.enabled, "短名别名首次解析独立启用动作");
        }

        [Test]
        public void Query_MalformedFullName_DegradesWithoutThrowing()
        {
            Assert.DoesNotThrow(() =>
            {
                Assert.IsFalse(_handler.GetBool("/Jump"));
                Assert.IsFalse(_handler.GetBool("Player/"));
            });
        }

        [TestCase(false, false, false, false)]
        [TestCase(true, true, false, false)]
        [TestCase(true, false, true, false)]
        [TestCase(true, false, false, true)]
        public void Init_PreconfiguredState_PreservesSuppression(bool isEnabled, bool isLocked,
            bool isUIPrevented, bool hasModal)
        {
            var handler = new UnityInputSystemBackend { m_InputActions = _asset };
            handler.Enabled = isEnabled;
            handler.LockPlayerController = isLocked;
            handler.PreventInteractionUI = isUIPrevented;
            handler.SetUIModal(hasModal);
            try
            {
                ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();
                Assert.AreEqual(isEnabled, handler.Enabled);
                Assert.AreEqual(!isEnabled || isLocked || hasModal, handler.LockPlayerController);
                Assert.AreEqual(!isEnabled || isUIPrevented, handler.PreventInteractionUI);
                Assert.AreEqual(isEnabled && !isLocked && !hasModal, _playerMap.enabled);
                Assert.AreEqual(isEnabled && !isUIPrevented, _uiMap.enabled);
            }
            finally
            {
                ((Moirai.Atropos.IServiceLifecycle)handler).Destroy();
            }
        }

        [Test]
        public void Init_OtherBackendsPreconfigured_PreservesState()
        {
            IInputService[] handlers =
            {
                new UIMobileInputBackend(),
#if ENABLE_LEGACY_INPUT_MANAGER
                new UnityInputManagerBackend(),
#endif
            };
            foreach (var handler in handlers)
            {
                handler.Enabled = false;
                handler.LockPlayerController = true;
                handler.PreventInteractionUI = true;
                handler.SetUIModal(true);
                try
                {
                    ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();
                    Assert.IsFalse(handler.Enabled);
                    Assert.IsTrue(handler.LockPlayerController);
                    Assert.IsTrue(handler.PreventInteractionUI);
                    Assert.IsFalse(handler.GetBool("Jump", "Player"));
                }
                finally
                {
                    ((Moirai.Atropos.IServiceLifecycle)handler).Destroy();
                }
            }
        }

        [Test]
        public void Suppression_MapReplacedAfterInit_AlignsCurrentMap()
        {
            _asset.Disable();
            _asset.RemoveActionMap(_playerMap);
            var map = new InputActionMap("Player");
            map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            _asset.AddActionMap(map);
            map.Enable();

            _handler.LockPlayerController = true;
            Assert.IsFalse(map.enabled, "压制扫描当前资产中动态替换的 Map");
            Assert.IsTrue(_uiMap.enabled);
            _handler.LockPlayerController = false;
            Assert.IsTrue(map.enabled);
            Assert.IsFalse(_playerMap.enabled, "已移除的 Map 不再受压制状态驱动");
        }

        [Test]
        public void AssetSwappedWithoutReload_QueriesKeepServingBoundAsset()
        {
            // 运行期直接改 m_InputActions 不再于下次查询时被自动接管：接管须显式调用 ReloadActions()
            var extraAsset = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = new InputActionMap("Player");
            map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            extraAsset.AddActionMap(map);
            try
            {
                _handler.m_InputActions = extraAsset;

                _handler.GetBool("Player/Jump");

                Assert.IsFalse(extraAsset.enabled, "未显式重载前不接管新资产");
                Assert.IsTrue(_asset.enabled, "查询仍服务已接管的资产");
            }
            finally
            {
                // 旧实现会把接管对象留在新资产上：先切回去再销毁，避免关停时对已销毁资产停用
                _handler.m_InputActions = _asset;
                _handler.GetBool("Player/Jump");
                Object.DestroyImmediate(extraAsset);
            }
        }

        [Test]
        public void ReloadActions_TakesOverNewAsset_AndReleasesPrevious()
        {
            var extraAsset = ScriptableObject.CreateInstance<InputActionAsset>();
            var extraPlayerMap = new InputActionMap("Player");
            extraPlayerMap.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            extraAsset.AddActionMap(extraPlayerMap);
            try
            {
                _handler.m_InputActions = extraAsset;

                _handler.ReloadActions();

                Assert.IsFalse(_asset.enabled, "重载时对称停用此前由处理器启用的资产");
                Assert.IsTrue(extraAsset.enabled, "新资产被接管启用");
                Assert.IsFalse(_handler.GetBool("Jump", "Player"), "新资产动作经查询键解析，无按键时为默认值");

                _handler.LockPlayerController = true;
                Assert.IsFalse(extraPlayerMap.enabled, "当前压制状态同步到新资产的上下文 Map");
                _handler.LockPlayerController = false;
                Assert.IsTrue(extraPlayerMap.enabled, "压制解除后新资产的 Map 恢复");
            }
            finally
            {
                // 切回原资产再销毁，避免关停时对已销毁资产停用
                _handler.m_InputActions = _asset;
                _handler.ReloadActions();
                Object.DestroyImmediate(extraAsset);
            }
        }

        [Test]
        public void FullNameQuery_PlayerSuppressed_DoesNotEnableAction()
        {
            _handler.LockPlayerController = true;
            _handler.GetBool("Player/Jump");
            Assert.IsFalse(_asset.FindAction("Player/Jump").enabled);
        }

        [Test]
        public void Init_PreEnabledAssetWithDisabledMap_AlignsUnsuppressedMaps()
        {
            var previousSettings = GameSettings.Internal_PeekHandler();
            GameSettings.Internal_UseHandler(new RecordingSettingHandler());
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = new InputActionMap("Player");
            map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            asset.AddActionMap(map);
            var uiMap = new InputActionMap("UI");
            uiMap.AddAction("Submit", InputActionType.Button, "<Keyboard>/enter");
            asset.AddActionMap(uiMap);

            var handler = new UnityInputSystemBackend { m_InputActions = asset };
            try
            {
                asset.Enable();
                map.Disable();
                Assert.IsTrue(asset.enabled, "UI Map 保持启用使资产仍处于部分启用态");
                Assert.IsFalse(map.enabled);

                ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();
                Assert.IsTrue(map.enabled, "会话初值未压制时初始化必须对齐受管 Map 启用面，即使压制位没有发生翻转");
            }
            finally
            {
                ((Moirai.Atropos.IServiceLifecycle)handler).Destroy();
                Object.DestroyImmediate(asset);
                GameSettings.Internal_UseHandler(previousSettings);
            }
        }
    }
}
#endif
