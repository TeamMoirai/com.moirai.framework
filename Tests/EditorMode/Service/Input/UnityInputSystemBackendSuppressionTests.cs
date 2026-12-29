#if ENABLE_INPUT_SYSTEM
using Kernel.GameSettings;
using Moirai.Atropos.Input;
using GameSettings = Moirai.Atropos.GameSettings;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using Moirai.Atropos;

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

    }
}
#endif
