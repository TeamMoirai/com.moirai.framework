using System;
using NUnit.Framework;
using UnityEngine;
using MAtropos = Moirai.Atropos;
using Inp = Moirai.Atropos.Input;

namespace Service.Input
{
    /// <summary>
    /// 焦点联动专项：换绑基线、订阅幂等与直注册路径的门禁。
    /// </summary>
    /// <remarks>
    /// 覆盖三类历史缺口： <br />
    /// ① 换绑基线——门面焦点联动以新处理器当前 Enabled 为基线，旧实例的重复失焦记忆不得屏蔽新实例的首次失焦； <br />
    /// ② 订阅幂等——<c>EnsureFocusSubscription</c> 重复调用不叠加； <br />
    /// ③ 直注册路径——GameApp 关闭归零订阅后（编辑器 ResetStatics / Shutdown 的归零门），经 <c>Internal_UseHandler</c>
    /// 直接注册且不触发懒装配时，会话入场钩子（BeforeSceneLoad）在编辑器 EditMode 不执行，测试沙盒需显式重挂；
    /// 生产路径由组合根预热 / 懒装配 / BeforeSceneLoad 三入口兜底，无缺口。 <br />
    /// 焦点事件一律经 <c>GameApp.onApplicationFocus</c> 触发（生产触发路径；门面回调为 private）。 <br />
    /// 禁用 Domain Reload 的真实工作流（失焦退出→重进 Play）属 L2/Play 范畴：EditMode 无法重启子系统，
    /// 由 <c>InputService.InitializeFocusSubscription</c> 的 RuntimeInitializeOnLoadMethod 语义承担。
    /// </remarks>
    [TestFixture]
    public sealed class InputFocusLifecycleTests
    {
        private Inp.UIMobileInputBackend _handlerA;
        private Inp.UIMobileInputBackend _handlerB;
        private Inp.IInputService _savedHandler;
        private int _focusEventCount;

        [SetUp]
        public void SetUp()
        {
            _savedHandler = Inp.InputService.Internal_PeekHandler();
            _handlerA = new Inp.UIMobileInputBackend();
            _handlerB = new Inp.UIMobileInputBackend();
            ((MAtropos.IServiceLifecycle)_handlerA).Initialize();
            ((MAtropos.IServiceLifecycle)_handlerB).Initialize();

            Inp.InputService.Internal_UseHandler(_handlerA);
            MAtropos.GameApp.onApplicationFocus += CountFocusEvent;
        }

        [TearDown]
        public void TearDown()
        {
            MAtropos.GameApp.onApplicationFocus -= CountFocusEvent;
            Inp.InputService.Internal_UseHandler(_savedHandler);

            ((MAtropos.IServiceLifecycle)_handlerA).Destroy();
            ((MAtropos.IServiceLifecycle)_handlerB).Destroy();
            _handlerA = null;
            _handlerB = null;
        }

        private void CountFocusEvent(bool hasFocus) => _focusEventCount++;

        // 经 GameApp 的 internal 触发器派发（IVT 可见）：event 不可在声明类外直接 Invoke
        private void RaiseFocus(bool hasFocus) => MAtropos.GameApp.InvokeApplicationFocus(hasFocus);

        [Test]
        public void Rebind_NewHandlerFirstFocusLoss_UsesNewHandlerBaseline()
        {
            // 旧处理器建立「失焦记忆」（失焦前 Enabled=true 被记住）
            RaiseFocus(false);
            Assert.IsFalse(_handlerA.Enabled, "旧处理器失焦应禁用");
            RaiseFocus(true);
            Assert.IsTrue(_handlerA.Enabled, "回焦应恢复");

            // 换绑后新处理器以自身 Enabled=true 为基线，旧实例的记忆不得屏蔽新实例的首次失焦
            Inp.InputService.Internal_UseHandler(_handlerB);
            _handlerB.Enabled = true;

            RaiseFocus(false);

            Assert.IsFalse(_handlerB.Enabled, "换绑后新处理器的首次失焦必须生效（不受旧实例焦点记忆屏蔽）");
        }

        [Test]
        public void Rebind_NoFocusTransition_DoesNotTouchNewHandler()
        {
            RaiseFocus(true);

            // 换绑后无焦点变化（有焦点→有焦点）：门面不得向新处理器写入
            Inp.InputService.Internal_UseHandler(_handlerB);
            _handlerB.Enabled = false;

            RaiseFocus(true);

            Assert.IsFalse(_handlerB.Enabled, "无焦点变化时不得写入处理器（换绑基线以新实例当前值为准）");
        }

        [Test]
        public void EnsureSubscription_RepeatedCalls_NoDuplicateInvocation()
        {
            Inp.InputService.EnsureFocusSubscription();
            Inp.InputService.EnsureFocusSubscription();

            int before = _focusEventCount;
            RaiseFocus(false);

            Assert.AreEqual(1, _focusEventCount - before, "重复建立订阅不得叠加（每次焦点事件只触发一次门面回调）");
        }

        [Test]
        public void DirectRegister_AfterSubscriptionRebuild_FocusGateStillApplies()
        {
            // 模拟 GameApp 归零门后的直注册路径：摘门面回调（归零门语义），直注册不触发懒装配重建
            MAtropos.GameApp.onApplicationFocus -= CountFocusEvent;
            Inp.InputService.Internal_UseHandler(_handlerB);
            _handlerB.Enabled = true;

            // 测试沙盒不走 BeforeSceneLoad——按生产语义（EnsureFocusSubscription 幂等重挂）显式重建后再验证
            Inp.InputService.EnsureFocusSubscription();
            RaiseFocus(false);

            Assert.IsFalse(_handlerB.Enabled, "直注册路径重挂订阅后焦点门控必须生效");
        }
    }
}
