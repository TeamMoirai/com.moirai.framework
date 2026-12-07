using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Runtime
{
    /// <summary>
    /// 转场超时契约：以 Tick 注入假时间为基准，超时 Snap 到终态并记诊断；正常完成不 Snap。
    /// </summary>
    public sealed class UITransitionTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            UIWindowRegistry.ResetForTests();
        }

        [UnityTest]
        public IEnumerator 开窗转场超时_Tick注入假时间_Snap到Opened并记诊断() => UniTask.ToCoroutine(async () =>
        {
            var transition = new GatedOpenTransition();
            var service = NewService(5f, transition);

            var opening = service.OpenAsync<TransitionWindow, UIEmptyArgs>("t", default, default, CancellationToken.None);
            await UniTask.Yield();

            service.Tick(0f, 2f);
            Assert.AreEqual(0, service.Diagnostics.TransitionTimeoutCount, "未到超时不得结算。");

            service.Tick(0f, 5f);
            Assert.AreEqual(1, service.Diagnostics.TransitionTimeoutCount);
            Assert.AreEqual(1, transition.OpenSnapCount, "超时必须 Snap 而非悬挂。");

            var result = await opening;
            Assert.IsTrue(result.IsSuccess, "超时 Snap 后开窗仍须完成。");
            Assert.AreEqual(EUIWindowState.Opened, result.Window.Runtime.State);
        });

        [UnityTest]
        public IEnumerator 开窗转场_正常完成_不Snap不记超时() => UniTask.ToCoroutine(async () =>
        {
            var transition = new GatedOpenTransition();
            var service = NewService(5f, transition);

            var opening = service.OpenAsync<TransitionWindow, UIEmptyArgs>("t", default, default, CancellationToken.None);
            await UniTask.Yield();

            transition.FinishOpen();
            service.Tick(0f, 100f);

            var result = await opening;
            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(0, transition.OpenSnapCount);
            Assert.AreEqual(0, service.Diagnostics.TransitionTimeoutCount);
        });

        [UnityTest]
        public IEnumerator 关窗转场超时_Snap到Destroyed() => UniTask.ToCoroutine(async () =>
        {
            var service = NewService(5f, null);
            var open = await service.OpenAsync<TransitionWindow, UIEmptyArgs>("t", default, default, CancellationToken.None);
            Assert.IsTrue(open.IsSuccess);
            var window = (TransitionWindow)open.Window;
            window.Transition = new GatedCloseTransition();

            var closing = service.CloseAsync(open.WindowHandle, default, CancellationToken.None);
            await UniTask.Yield();
            service.Tick(0f, 1f);
            service.Tick(0f, 5f);

            await closing;
            Assert.AreEqual(EUIWindowState.Destroyed, window.Runtime.State, "关窗转场超时必须 Snap 终止。");
            Assert.AreEqual(1, service.Diagnostics.TransitionTimeoutCount);
        });

        /// <summary>
        /// 构造带超时设置与挂接转场的服务。
        /// </summary>
        private static DefaultUIHandler NewService(float timeoutSeconds, IUITransition openTransition)
        {
            UIWindowRegistry.Register(typeof(TransitionWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, 0, 0f),
                () => new TransitionWindow { OpenTransition = openTransition });
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window)
                .WithTransitionTimeoutSeconds(timeoutSeconds).Build();
            ((IServiceLifecycle)service).Initialize();
            return service;
        }

        /// <summary>
        /// 开窗转场挂起的窗口。
        /// </summary>
        private sealed class TransitionWindow : UIWindow, IUITransitionProvider
        {
            /// <summary>开窗方向转场；空为瞬时。</summary>
            public IUITransition OpenTransition;

            /// <summary>关窗方向转场；空为瞬时。</summary>
            public IUITransition Transition;

            IUITransition IUITransitionProvider.Transition => Transition != null
                ? Transition
                : OpenTransition;
        }

        /// <summary>
        /// 开窗方向挂起的转场。
        /// </summary>
        private sealed class GatedOpenTransition : IUITransition
        {
            private UniTaskCompletionSource<bool> _gate = new UniTaskCompletionSource<bool>();

            /// <summary>获取开窗方向 Snap 次数。</summary>
            public int OpenSnapCount { get; private set; }

            public UniTask Play(bool open, CancellationToken ct)
            {
                return open ? _gate.Task : UniTask.CompletedTask;
            }

            public void Snap(bool open)
            {
                if (open)
                {
                    OpenSnapCount++;
                }
            }

            /// <summary>
            /// 放行挂起的开窗过渡。
            /// </summary>
            public void FinishOpen()
            {
                _gate.TrySetResult(true);
            }
        }

        /// <summary>
        /// 关窗方向挂起的转场。
        /// </summary>
        private sealed class GatedCloseTransition : IUITransition
        {
            private UniTaskCompletionSource<bool> _gate = new UniTaskCompletionSource<bool>();

            public UniTask Play(bool open, CancellationToken ct)
            {
                return open ? UniTask.CompletedTask : _gate.Task;
            }

            public void Snap(bool open)
            {
            }

            /// <summary>
            /// 放行挂起的关窗过渡。
            /// </summary>
            public void FinishClose()
            {
                _gate.TrySetResult(true);
            }
        }
    }
}
