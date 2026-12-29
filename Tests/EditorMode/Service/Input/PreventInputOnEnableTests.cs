using System.Collections.Generic;
using System.Reflection;
using Moirai.Atropos.Input;
using NUnit.Framework;
using UnityEngine;
using Moirai.Atropos;

namespace Service.Input
{
    /// <summary>
    /// <see cref="PreventInputOnEnable"/> 所有权语义测试：OnDisable 仅恢复本组件实际修改过的标志，未勾选选项不得触碰全局状态。
    /// </summary>
    /// <remarks>
    /// Edit Mode 下普通 MonoBehaviour 不自动调用 OnEnable/OnDisable，经反射唤起生命周期（反射白名单用途）；勾选字段是 internal，直接赋值。 <br />
    /// 经 <c>InputService.Handler</c> 注入真实 UIMobile 后端（InternalsVisibleTo + 生成的 setter）。
    /// </remarks>
    [TestFixture]
    public sealed class PreventInputOnEnableTests
    {
        private static readonly BindingFlags InstancePrivate =
            BindingFlags.NonPublic | BindingFlags.Instance;

        private readonly List<GameObject> _objects = new List<GameObject>();
        private UIMobileInputBackend _handler;
        private IInputService _savedHandler;

        [SetUp]
        public void SetUp()
        {
            _savedHandler = InputService.Internal_PeekHandler();
            _handler = new UIMobileInputBackend();
            // 直驱初始化（Context 缺席 → 仅后端状态机接线）+ 无注册语义的槽位换入：
            // 生成的 setter 现在带容器注册副作用，测试沙盒不得走它
            ((Moirai.Atropos.IServiceLifecycle)_handler).Initialize();
            InputService.Internal_UseHandler(_handler);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _objects)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _objects.Clear();

            if (_handler != null)
            {
                ((Moirai.Atropos.IServiceLifecycle)_handler).Destroy();
                _handler = null;
            }

            InputService.Internal_UseHandler(_savedHandler);
        }

        private PreventInputOnEnable CreateComponent(bool lockPlayer, bool preventUi)
        {
            var go = new GameObject("prevent-input");
            _objects.Add(go);
            var component = go.AddComponent<PreventInputOnEnable>();
            component.m_LockPlayerController = lockPlayer;
            component.m_PreventInteractionUI = preventUi;
            return component;
        }

        private static void Invoke(PreventInputOnEnable component, string method)
        {
            component.GetType().GetMethod(method, InstancePrivate)
                .Invoke(component, null);
        }

        [Test]
        public void OnlyLockEnabled_OnDisable_DoesNotTouchPreventUI()
        {
            // 业务侧主动打开了 PreventInteractionUI，本组件只勾了 Lock
            GameApp.Input.PreventInteractionUI = true;
            Assert.IsFalse(GameApp.Input.LockPlayerController);

            var component = CreateComponent(lockPlayer: true, preventUi: false);
            Invoke(component, "OnEnable");

            Assert.IsTrue(GameApp.Input.LockPlayerController);
            Assert.IsTrue(GameApp.Input.PreventInteractionUI);

            Invoke(component, "OnDisable");

            Assert.IsFalse(GameApp.Input.LockPlayerController, "自己改过的 Lock 应还原");
            Assert.IsTrue(GameApp.Input.PreventInteractionUI, "未勾选的 PreventUI 不得被误清");
        }

        [Test]
        public void EnabledWhileModalOpen_DisableAfterModalCloses_DoesNotLeaveStickyLock()
        {
            // 回归 B8：模态期间启用时，「原值」若取含模态派生的有效读数就会存成 true，禁用时写回造成锁死
            _handler.SetUIModal(true);
            var component = CreateComponent(lockPlayer: true, preventUi: false);
            Invoke(component, "OnEnable");
            _handler.SetUIModal(false);
            Assert.IsTrue(GameApp.Input.LockPlayerController, "模态关闭后组件仍启用，锁必须保持");

            Invoke(component, "OnDisable");

            Assert.IsFalse(GameApp.Input.LockPlayerController, "组件禁用后不得把模态派生值当原值写回造成锁死");
        }

        [Test]
        public void EnabledBeforeHandlerReady_StartRetry_AcquiresLocks()
        {
            // 首场景组件 OnEnable 早于组合根装配（AfterSceneLoad）：处理器未就绪时先不取锁，Start 补取
            InputService.Internal_UseHandler(null);
            var component = CreateComponent(lockPlayer: true, preventUi: true);

            Invoke(component, "OnEnable");
            Assert.IsFalse(GameApp.Input.LockPlayerController, "前置：处理器未就绪时玩家锁不得生效");
            Assert.IsFalse(GameApp.Input.PreventInteractionUI, "前置：处理器未就绪时 UI 锁不得生效");

            _handler = new UIMobileInputBackend();
            ((Moirai.Atropos.IServiceLifecycle)_handler).Initialize();
            InputService.Internal_UseHandler(_handler);
            Invoke(component, "Start");

            Assert.IsTrue(GameApp.Input.LockPlayerController, "Start 补取后玩家锁生效");
            Assert.IsTrue(GameApp.Input.PreventInteractionUI, "Start 补取后 UI 锁生效");

            Invoke(component, "OnDisable");
            Assert.IsFalse(GameApp.Input.LockPlayerController, "禁用后玩家锁释放");
            Assert.IsFalse(GameApp.Input.PreventInteractionUI, "禁用后 UI 锁释放");
        }
    }
}
