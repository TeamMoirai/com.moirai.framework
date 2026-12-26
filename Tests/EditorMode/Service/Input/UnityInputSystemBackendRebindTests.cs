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
            _previousHandler = GameSettings.Internal_PeekHandler();
            GameSettings.Internal_UseHandler(_settings);
            ((IServiceLifecycle)_handler).Initialize();
        }

        [TearDown]
        public void TearDown()
        {
            ((IServiceLifecycle)_handler).Destroy();
            UnityEngine.Object.DestroyImmediate(_asset);
            if (_extraAsset != null) UnityEngine.Object.DestroyImmediate(_extraAsset);
            _extraAsset = null;
            GameSettings.Internal_UseHandler(_previousHandler);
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
        public void TryGetBindingOverride_AfterApply_ReturnsSnapshot()
        {
            _handler.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));

            Assert.IsTrue(_handler.TryGetBindingOverride("Jump", "Player", out var data));
            Assert.AreEqual("<Keyboard>/e", data.Path);
            Assert.IsNull(data.PartName);
            Assert.AreEqual(0, data.BindingIndex, "快照指出覆写所在的绑定索引");
        }

        [Test]
        public void TryGetBindingOverride_WithoutOverride_ReturnsFalse()
        {
            Assert.IsFalse(_handler.TryGetBindingOverride("Jump", "Player", out _), "无覆写时无快照");
        }

        [Test]
        public void ResetBinding_RemovesOverride_AndUpdatesPersistedStore()
        {
            _handler.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));

            _handler.ResetBinding("Jump", "Player");

            var action = _asset.FindAction("Player/Jump");
            Assert.AreEqual("<Keyboard>/space", action.bindings[0].effectivePath, "重置回到资产默认");
            Assert.IsFalse(_handler.TryGetBindingOverride("Jump", "Player", out _));
            Assert.IsFalse(HasStoredOverrides, "已无覆写时持久化键同步清除");
        }

        [Test]
        public void ResetAllBindings_ClearsEveryAction_AndPersistedStore()
        {
            _handler.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));
            _handler.ApplyBindingOverride("Submit", "UI", new InputBindingData("<Keyboard>/q"));

            _handler.ResetAllBindings();

            Assert.AreEqual("<Keyboard>/space", _asset.FindAction("Player/Jump").bindings[0].effectivePath);
            Assert.AreEqual("<Keyboard>/enter", _asset.FindAction("UI/Submit").bindings[0].effectivePath);
            Assert.IsFalse(HasStoredOverrides);
        }

        [Test]
        public void ApplyBindingOverride_EmptyPath_RestoresDefault()
        {
            _handler.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));

            _handler.ApplyBindingOverride("Jump", "Player", default);

            var action = _asset.FindAction("Player/Jump");
            Assert.AreEqual("<Keyboard>/space", action.bindings[0].effectivePath, "空路径即移除覆写");
        }

        [Test]
        public void ApplyBindingOverride_UnknownAction_DoesNotThrow()
        {
            Assert.DoesNotThrow(() =>
                _handler.ApplyBindingOverride("Missing", "Player", new InputBindingData("<Keyboard>/e")));
            Assert.IsFalse(_handler.TryGetBindingOverride("Missing", "Player", out _));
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
        public void RebindOptions_Default_ExcludesMouseAndTouch_AndIgnoresNestedConflicts()
        {
            Assert.IsFalse(default(InputRebindOptions).IncludeMouseAndTouch, "结构体默认值即屏蔽鼠标触屏，漏传 options 不误落绑");
            Assert.IsFalse(InputRebindOptions.Default.IncludeMouseAndTouch, "缺省选项屏蔽鼠标触屏");
            Assert.AreEqual(ERebindConflictPolicy.Fail, InputRebindOptions.Default.ConflictPolicy, "缺省冲突即失败");
            Assert.IsFalse(InputRebindOptions.Default.ConflictOnNestedControls, "缺省不把父子控件判冲突");
        }

        [Test]
        public void RebindAsync_UnknownAction_CompletesNotRebindable()
        {
            var result = _handler.RebindAsync("Missing", "Player", InputRebindOptions.Default,
                CancellationToken.None).GetAwaiter().GetResult();

            Assert.AreEqual(ERebindOutcome.NotRebindable, result.Outcome);
        }

        [Test]
        public void RebindAsync_MalformedActionPath_ReturnsNotRebindable()
        {
            Assert.DoesNotThrow(() =>
            {
                var task = _handler.RebindAsync("/Jump", "", InputRebindOptions.Default, CancellationToken.None);
                Assert.IsTrue(task.GetAwaiter().IsCompleted);
                Assert.AreEqual(ERebindOutcome.NotRebindable, task.GetAwaiter().GetResult().Outcome);
            });
        }

        [Test]
        public void RebindAsync_MissingPartName_CompletesNotRebindable()
        {
            EditAssetAndRestart(() =>
            {
                var move = _playerMap.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
                move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w");
            });

            var task = _handler.RebindAsync("Move", "Player",
                new InputRebindOptions { ConflictPolicy = ERebindConflictPolicy.Fail, PartName = "Diagonal" },
                CancellationToken.None);

            Assert.IsTrue(task.GetAwaiter().IsCompleted);
            Assert.AreEqual(ERebindOutcome.NotRebindable, task.GetAwaiter().GetResult().Outcome, "所指部件不存在时不进入监听");
        }

        [Test]
        public void RebindAsync_ExplicitDeviceWithoutBinding_CompletesNotRebindable()
        {
            var task = _handler.RebindAsync("Jump", "Player",
                new InputRebindOptions { ConflictPolicy = ERebindConflictPolicy.Fail, TargetDevice = "Joystick" },
                CancellationToken.None);

            Assert.IsTrue(task.GetAwaiter().IsCompleted);
            Assert.AreEqual(ERebindOutcome.NotRebindable, task.GetAwaiter().GetResult().Outcome, "该设备在动作上没有绑定时不进入监听");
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

        [Test]
        public void RebindAsync_AfterStart_ActionDisabled()
        {
            var task = _handler.RebindAsync("Jump", "Player", InputRebindOptions.Default, CancellationToken.None);

            var jump = _asset.FindAction("Player/Jump");
            Assert.IsFalse(jump.enabled, "监听期动作禁用，避免重绑触发 gameplay 查询");

            ((IServiceLifecycle)_handler).Destroy();
            var shutdownResult = task.GetAwaiter().GetResult();
            Assert.AreEqual(ERebindOutcome.Cancelled, shutdownResult.Outcome, "后端关停取消未决监听");
        }

        [Test]
        public void RebindAsync_PreCanceledToken_CompletesCancelledWithoutListening()
        {
            var jump = _asset.FindAction("Player/Jump");
            Assert.IsTrue(jump.enabled);

            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                var task = _handler.RebindAsync("Jump", "Player", InputRebindOptions.Default, cts.Token);

                Assert.IsTrue(task.GetAwaiter().IsCompleted, "预取消令牌必须立即完成，不得留下永不终结的监听");
                var result = task.GetAwaiter().GetResult();
                Assert.AreEqual(ERebindOutcome.Cancelled, result.Outcome);
                Assert.IsTrue(jump.enabled, "预取消会话未开始监听，不得遗留禁用动作");
            }
        }

        [Test]
        public void RebindAsync_SuppressionFlipDuringListening_KeepsTargetDisabled()
        {
            // 压制翻转解除时 Map.Enable() 会无条件复活单独禁用的动作——监听期目标动作必须被会话补回禁用；
            // 会话经取消令牌终结（不走 Destroy：关停序列末尾对称释放资产会整体禁用全部动作，不能作为启停断言点）
            var jump = _asset.FindAction("Player/Jump");
            using (var cts = new CancellationTokenSource())
            {
                var task = _handler.RebindAsync("Jump", "Player", InputRebindOptions.Default, cts.Token);
                Assert.IsFalse(jump.enabled, "监听期动作禁用");

                _handler.LockPlayerController = true;
                _handler.LockPlayerController = false;

                Assert.IsFalse(jump.enabled, "监听中压制翻转解除后目标动作不得被 Map.Enable 复活（gameplay 查询泄漏）");

                cts.Cancel();
                var result = task.GetAwaiter().GetResult();
                Assert.AreEqual(ERebindOutcome.Cancelled, result.Outcome);
                Assert.IsTrue(jump.enabled, "会话终结后按压制态恢复启用");
            }
        }

        [Test]
        public void RebindAsync_CancelEventAndTask_CarrySameResult()
        {
            // 终态统一：事件与任务携带同一份结果
            InputRebindEvent? published = null;
            void Capture(in InputRebindEvent e) => published = e;
            EventDelegate<InputRebindEvent> subscriber = Capture;
            EventBus.Subscribe(subscriber);
            try
            {
                using (var cts = new CancellationTokenSource())
                {
                    var task = _handler.RebindAsync("Jump", "Player", InputRebindOptions.Default, cts.Token);
                    cts.Cancel();
                    var result = task.GetAwaiter().GetResult();

                    Assert.IsNotNull(published, "终态事件已发布");
                    Assert.AreEqual(result.Outcome, published.Value.Outcome);
                    Assert.AreEqual(result.ActionGroup, published.Value.ActionGroup);
                    Assert.AreEqual(result.ActionName, published.Value.ActionName);
                }
            }
            finally
            {
                EventBus.Unsubscribe(subscriber);
            }
        }

        [Test]
        public void RebindAsync_EventSubscriberThrowsDuringCancel_TaskStillCompletes()
        {
            // 事件重入口径：终态事件订阅者抛异常（编辑器派发策略向发布调用栈上抛）时，
            // CompleteTerminal 的 finally 保证任务完成；异常沿关停链冒出由 LifecycleMachine 捕获记 Error（LogAssert 声明预期）
            var task = _handler.RebindAsync("Jump", "Player", InputRebindOptions.Default, CancellationToken.None);

            void ThrowingSubscriber(in InputRebindEvent _) => throw new InvalidOperationException("订阅者爆炸");
            EventDelegate<InputRebindEvent> bomb = ThrowingSubscriber;
            EventBus.Subscribe(bomb);

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("订阅者爆炸"));
            try
            {
                ((IServiceLifecycle)_handler).Destroy();
            }
            finally
            {
                EventBus.Unsubscribe(bomb);
            }

            Assert.IsTrue(task.GetAwaiter().IsCompleted, "订阅者异常不得使等待方任务悬挂");
            Assert.AreEqual(ERebindOutcome.Cancelled, task.GetAwaiter().GetResult().Outcome);
        }

        [Test]
        public void RebindAsync_AssetReloadDuringListening_SessionStaysBoundToOriginalAction()
        {
            // 资产重载期间旧会话归属：会话持有旧资产动作引用，终结（取消）也落在旧资产上；新资产动作不受旧会话终结牵连。
            // 经取消令牌终结（重载释放旧资产会整体禁用全部动作，不作启停断言点）
            var originalJump = _asset.FindAction("Player/Jump");
            using (var cts = new CancellationTokenSource())
            {
                var task = _handler.RebindAsync("Jump", "Player", InputRebindOptions.Default, cts.Token);
                Assert.IsFalse(originalJump.enabled);

                _extraAsset = ScriptableObject.CreateInstance<InputActionAsset>();
                var map = new InputActionMap("Player");
                map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
                _extraAsset.AddActionMap(map);
                _handler.m_InputActions = _extraAsset;
                _handler.ReloadActions();
                var newJump = _extraAsset.FindAction("Player/Jump");

                cts.Cancel();
                var result = task.GetAwaiter().GetResult();
                Assert.AreEqual(ERebindOutcome.Cancelled, result.Outcome, "旧会话在旧资产动作上终结");
                Assert.IsTrue(originalJump.enabled, "终结恢复落在旧资产动作上");
                Assert.IsTrue(newJump.enabled, "新资产动作不受旧会话终结牵连（监听期禁用只针对会话持有的旧动作）");
            }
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
        public void TryGetBindingOverride_PlayerSuppressed_StillReturnsSnapshot()
        {
            // 设置页在模态打开时仍要能显示当前按键：覆写回读不经压制门控
            _handler.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));
            _handler.LockPlayerController = true;
            Assert.IsTrue(_handler.LockPlayerController);

            bool found = _handler.TryGetBindingOverride("Jump", "Player", out var data);

            Assert.IsTrue(found, "覆写回读不受玩家压制影响");
            Assert.AreEqual("<Keyboard>/e", data.Path);
        }

        [Test]
        public void TryGetBindingOverride_HandlerDisabled_StillReturnsSnapshot()
        {
            _handler.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));
            _handler.Enabled = false;

            bool found = _handler.TryGetBindingOverride("Jump", "Player", out var data);

            Assert.IsTrue(found, "覆写回读不受全局 Enabled 门控影响");
            Assert.AreEqual("<Keyboard>/e", data.Path);
        }

        [Test]
        public void ResetBinding_HandlerDisabled_StillResets()
        {
            _handler.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));
            _handler.Enabled = false;

            _handler.ResetBinding("Jump", "Player");

            var action = _asset.FindAction("Player/Jump");
            Assert.AreEqual("<Keyboard>/space", action.bindings[0].effectivePath, "禁用态下仍可重置");
            Assert.IsFalse(action.enabled, "禁用态下重置不得把动作重新启用");
            Assert.IsFalse(HasStoredOverrides);
        }

        [Test]
        public void ResetBinding_PlayerSuppressed_StillResets()
        {
            _handler.ApplyBindingOverride("Jump", "Player", new InputBindingData("<Keyboard>/e"));
            _handler.LockPlayerController = true;

            _handler.ResetBinding("Jump", "Player");

            Assert.AreEqual("<Keyboard>/space", _asset.FindAction("Player/Jump").bindings[0].effectivePath, "压制态下仍可重置");
            Assert.IsFalse(_asset.FindAction("Player/Jump").enabled, "压制态下重置不得把动作重新启用");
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
