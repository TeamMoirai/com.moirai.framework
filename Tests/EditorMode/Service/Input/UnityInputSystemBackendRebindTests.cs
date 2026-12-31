#if ENABLE_INPUT_SYSTEM
using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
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
    /// 重绑定覆写读写与会话契约的门禁：代码构造 InputActionAsset，断言覆写落点、回读快照、落盘与监听会话的各项保证。
    /// </summary>
    /// <remarks>
    /// 只断覆写状态与会话契约，不模拟设备输入（交互式落绑经 RebindingOperation 依赖真实设备事件流，由 PlayMode / Player 侧承担）； <br />
    /// 设置存储换 RecordingSettingHandler 记数替身，用例不碰 persistentDataPath。
    /// </remarks>
    [TestFixture]
    public sealed class UnityInputSystemBackendRebindTests
    {
        private InputActionAsset _asset;
        private InputActionMap _playerMap;
        private InputActionMap _uiMap;
        private UnityInputSystemBackend _handler;
        private GameSettingStore _previousHandler;
        private RecordingSettingHandler _settings;
        private InputActionAsset _extraAsset;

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

            _settings = new RecordingSettingHandler();
            _previousHandler = GameSettings.Internal_PeekBackend();
            GameSettings.Internal_UseBackend(_settings);
            ((IServiceLifecycle)_handler).Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            ((IServiceLifecycle)_handler).Destroy();
            UnityEngine.Object.DestroyImmediate(_asset);
            if (_extraAsset != null) UnityEngine.Object.DestroyImmediate(_extraAsset);
            _extraAsset = null;
            GameSettings.Internal_UseBackend(_previousHandler);
        }

        private bool HasStoredOverrides => GameSettings.HasSetting(GameConstant.Setting.INPUT_REBIND_OVERRIDES);

        /// <summary>
        /// 资产动作启用期间引擎不允许增删动作：关停后端（停用动作表）→ 改结构 → 重新初始化。
        /// </summary>
        private void EditAssetAndRestart(Action edit)
        {
            ((IServiceLifecycle)_handler).Destroy();
            edit();
            ((IServiceLifecycle)_handler).Initialize();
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
        public void ApplyBindingOverride_Path_OverridesEffectiveBinding()
        {
            _handler.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));

            var action = _asset.FindAction("Player/Jump");
            Assert.AreEqual("<Keyboard>/e", action.bindings[0].effectivePath, "生效路径换为新控件");
            Assert.AreEqual("<Keyboard>/space", action.bindings[0].path, "资产原始绑定不被篡改");
            Assert.IsTrue(HasStoredOverrides, "落绑即整体落盘");
        }

        [Test]
        public void ApplyBindingOverride_GamepadPath_OverridesGamepadBindingOnly()
        {
            // B1：落点按路径所属设备类别选择，不得改掉键盘绑定
            // AddAction 只接一条绑定（第二根字符串实参会被当成 interactions），手柄绑定另行追加
            EditAssetAndRestart(() => _playerMap.AddAction("Fire", InputActionType.Button, "<Keyboard>/f")
                .AddBinding("<Gamepad>/buttonNorth"));
            var fire = _asset.FindAction("Player/Fire");

            _handler.ApplyBindingOverride("Fire", "Player", new InputBindingData("<Gamepad>/buttonSouth"));

            Assert.AreEqual("<Gamepad>/buttonSouth", fire.bindings[1].effectivePath, "手柄路径应落到手柄绑定");
            Assert.AreEqual("<Keyboard>/f", fire.bindings[0].effectivePath, "键盘绑定不受影响");
        }

        [Test]
        public void Restart_RestoresOverridesFromPersistedStore()
        {
            InputActionAsset cleanAsset = UnityEngine.Object.Instantiate(_asset);
            try
            {
                Assert.AreNotSame(_asset, cleanAsset, "前置：重启落在另一份资产实例上，内存覆写不随行");
                _handler.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));
                var restored = RestartOnCleanAsset(cleanAsset);

                Assert.AreEqual("<Keyboard>/e", cleanAsset.FindAction("Player/Jump").bindings[0].effectivePath,
                    "重启后按存档还原覆写");
                ((IServiceLifecycle)restored).Destroy();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cleanAsset);
            }
        }

        [Test]
        public void RebindAsync_ConcurrentCallOnSameAction_SecondCancelsFirst()
        {
            var jump = _asset.FindAction("Player/Jump");

            var first = _handler.RebindAsync("Jump", "Player", InputRebindOptions.Default, CancellationToken.None);
            Assert.IsFalse(jump.enabled, "监听期动作禁用");

            var second = _handler.RebindAsync("Jump", "Player", InputRebindOptions.Default, CancellationToken.None);

            var firstResult = first.GetAwaiter().GetResult();
            Assert.AreEqual(ERebindOutcome.Cancelled, firstResult.Outcome, "同动作重复发起使前一个取消");
            Assert.IsFalse(second.GetAwaiter().IsCompleted, "后发起的会话仍在监听");
        }

        [UnityTest]
        public IEnumerator RebindAsync_BackgroundCancellation_CompletesOnMainThread()
        {
            using (var cts = new CancellationTokenSource())
            {
                var task = _handler.RebindAsync("Jump", "Player", InputRebindOptions.Default, cts.Token);
                int mainThreadId = Thread.CurrentThread.ManagedThreadId;
                int completionThreadId = 0;
                var awaiter = task.GetAwaiter();
                awaiter.OnCompleted(() => completionThreadId = Thread.CurrentThread.ManagedThreadId);

                Task cancellation = Task.Run(() => cts.Cancel());
                for (int frame = 0; frame < 120 && !cancellation.IsCompleted; frame++) yield return null;
                Assert.IsTrue(cancellation.IsCompleted, "令牌回调不得等待主线程完成取消");
                cancellation.GetAwaiter().GetResult();
                for (int frame = 0; frame < 120 && !awaiter.IsCompleted; frame++)
                {
                    MainThreadDispatcher.Pump();
                    yield return null;
                }

                Assert.IsTrue(awaiter.IsCompleted);
                Assert.AreEqual(ERebindOutcome.Cancelled, awaiter.GetResult().Outcome);
                Assert.AreEqual(mainThreadId, completionThreadId);
                Assert.IsTrue(_asset.FindAction("Player/Jump").enabled);
            }
        }

        [Test]
        public void AssetReload_WithPersistedOverride_DoesNotLoadOrCancelSession()
        {
            _handler.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));
            var task = _handler.RebindAsync("Jump", "Player", InputRebindOptions.Default, CancellationToken.None);

            _extraAsset = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = new InputActionMap("Player");
            map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            _extraAsset.AddActionMap(map);
            _handler.m_InputActions = _extraAsset;

            _handler.ReloadActions();

            var reboundJump = _extraAsset.FindAction("Player/Jump");
            Assert.AreEqual("<Keyboard>/space", reboundJump.bindings[0].effectivePath,
                "重载只更换接管对象，不加载持久化覆写");
            Assert.IsFalse(task.GetAwaiter().IsCompleted, "重载不取消旧资产上的会话");
            reboundJump.Disable();
            _handler.GetBool("Jump");
            Assert.IsTrue(reboundJump.enabled, "短名查询键首次解析时启用动作，不受重载影响");
            ((IServiceLifecycle)_handler).Destroy();
            Assert.AreEqual(ERebindOutcome.Cancelled, task.GetAwaiter().GetResult().Outcome);
        }
    }
}
#endif
