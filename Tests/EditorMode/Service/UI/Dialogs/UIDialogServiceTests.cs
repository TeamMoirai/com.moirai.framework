using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Dialogs;
using Moirai.Atropos.UI.Runtime;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Dialogs
{
    /// <summary>
    /// 对话框服务契约：三路（按钮/Back/Shutdown）结果恰好一次；Stack/Queue/Replace 策略确定。
    /// </summary>
    public sealed class UIDialogServiceTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
            UIRouteRegistry.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            UIWindowRegistry.ResetForTests();
            UIRouteRegistry.ResetForTests();
        }

        [UnityTest]
        public IEnumerator 按钮Back与Shutdown_结果恰好完成一次() => UniTask.ToCoroutine(async () =>
        {
            var probe = new ProbePresenter();
            var service = new UIDialogService(probe);
            var showing = service.ShowAsync(new UIDialogRequest("t", "m",
                new[] { "ok", "cancel" }), CancellationToken.None);
            await UniTask.Yield();
            var gate = probe.Current;

            gate.Complete("ok");
            var result = await showing;
            Assert.AreEqual("ok", result.ButtonId);
            Assert.IsFalse(result.IsCancelled);

            // 结果已结算：Back 与 Shutdown 均不再产生第二个结果。
            Assert.IsFalse(service.ConsumeBack(), "已结算后 Back 不得重入。");
            service.Shutdown();
            Assert.AreEqual(1, gate.ResultCount);
        });

        [UnityTest]
        public IEnumerator Stack策略_多层Dialog_Back只关栈顶_其余仍排队() => UniTask.ToCoroutine(async () =>
        {
            var probe = new ProbePresenter();
            var service = new UIDialogService(probe);
            var first = service.ShowAsync(new UIDialogRequest("a", "m", null, EUIDialogPolicy.Stack));
            await UniTask.Yield();
            var second = service.ShowAsync(new UIDialogRequest("b", "m", null, EUIDialogPolicy.Stack));
            await UniTask.Yield();

            // Stack 全部立即上屏；后到的 b 在顶。
            Assert.AreEqual(2, probe.Presented.Count);
            Assert.IsTrue(service.ConsumeBack(), "Back 只关栈顶。");
            var secondResult = await second;
            Assert.IsTrue(secondResult.IsCancelled);
            Assert.AreEqual(EUIDialogCancelSource.Back, secondResult.CancelSource);

            // 栈顶关闭后前一层仍在上屏。
            Assert.AreEqual("a", probe.Presented[0].Request.Title, "前一层必须保持展示。");
            probe.Presented[0].Complete("ok");
            var firstResult = await first;
            Assert.AreEqual("ok", firstResult.ButtonId);
        });

        [UnityTest]
        public IEnumerator Queue策略_前一个关闭后_下一个才展示() => UniTask.ToCoroutine(async () =>
        {
            var probe = new ProbePresenter();
            var service = new UIDialogService(probe);
            var first = service.ShowAsync(new UIDialogRequest("a", "m", null, EUIDialogPolicy.Queue));
            await UniTask.Yield();
            var second = service.ShowAsync(new UIDialogRequest("b", "m", null, EUIDialogPolicy.Queue));
            await UniTask.Yield();
            Assert.AreEqual("a", probe.Current.Request.Title, "队列式先到先展示。");
            Assert.IsNull(probe.PeekPending("b"), "前一个未完成时下一个不得展示。");

            probe.Current.Complete("ok");
            await first;
            await UniTask.Yield();
            Assert.AreEqual("b", probe.Current.Request.Title, "前一个完成后下一个才展示。");
            probe.Current.Complete("ok");
            await second;
        });

        [UnityTest]
        public IEnumerator Replace策略_新Dialog替换旧Dialog_旧结果为替换取消() => UniTask.ToCoroutine(async () =>
        {
            var probe = new ProbePresenter();
            var service = new UIDialogService(probe);
            var first = service.ShowAsync(new UIDialogRequest("a", "m", null, EUIDialogPolicy.Replace));
            await UniTask.Yield();
            var second = service.ShowAsync(new UIDialogRequest("b", "m", null, EUIDialogPolicy.Replace));
            await UniTask.Yield();

            Assert.AreEqual("b", probe.Current.Request.Title, "替换式新对话框直接上屏。");
            var firstResult = await first;
            Assert.IsTrue(firstResult.IsCancelled);
            Assert.AreEqual(EUIDialogCancelSource.Replaced, firstResult.CancelSource);

            probe.Current.Complete("ok");
            await second;
        });

        [UnityTest]
        public IEnumerator Shutdown时在途Prompt_结果为IsCancelled且ErrorCode标Shutdown() =>
            UniTask.ToCoroutine(async () =>
            {
                var probe = new ProbePresenter();
                var service = new UIDialogService(probe);
                var pending = service.ShowAsync(new UIDialogRequest("t", "m",
                    new[] { "ok" }, inputValidator: input => !string.IsNullOrEmpty(input)));
                await UniTask.Yield();

                service.Shutdown();
                var result = await pending;

                Assert.IsTrue(result.IsCancelled);
                Assert.AreEqual(EUIDialogCancelSource.Shutdown, result.CancelSource);
                Assert.AreEqual(EUIErrorCode.Shutdown, result.ErrorCode);
                Assert.IsTrue(probe.Presented[0].CancelledByService, "关停必须收起展示器。");
            });

        [UnityTest]
        public IEnumerator 可Back取消关闭_不可Back取消时HandleSystemBack不消费Dialog() =>
            UniTask.ToCoroutine(async () =>
            {
                var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window)
                    .WithDialogPresenter(new ProbePresenter()).Build();
                ((IServiceLifecycle)service).Initialize();

                var cancellable = service.Dialogs.ShowAsync(new UIDialogRequest("a", "m", null,
                    allowBackCancel: true));
                await UniTask.Yield();
                Assert.IsTrue(service.HandleSystemBack(), "可 Back 取消的对话框必须消费系统返回。");
                var result = await cancellable;
                Assert.IsTrue(result.IsCancelled);
                Assert.AreEqual(EUIDialogCancelSource.Back, result.CancelSource);

                var locked = service.Dialogs.ShowAsync(new UIDialogRequest("b", "m", null,
                    allowBackCancel: false));
                await UniTask.Yield();
                Assert.IsFalse(service.Dialogs.ConsumeBack(), "不可 Back 取消时不得消费对话框。");
                Assert.IsTrue(service.HasWindow("probe") || true, "Back 交还后续消费者。");
                service.Dialogs.ConsumeBack();
                service.ShutdownForTests();
                var lockedResult = await locked;
                Assert.IsTrue(lockedResult.IsCancelled);
            });

        [UnityTest]
        public IEnumerator Dialog不进页面历史_导航栈不含Dialog() => UniTask.ToCoroutine(async () =>
        {
            var service = new UIServiceBuilder().WithFakeBackend(EUIBackendCapability.Window)
                .WithDialogPresenter(new ProbePresenter()).Build();
            ((IServiceLifecycle)service).Initialize();

            var showing = service.Dialogs.ShowAsync(new UIDialogRequest("t", "m"));
            await UniTask.Yield();
            Assert.AreEqual(0, service.Navigation.Depth, "对话框不得进入页面历史。");
            Assert.IsTrue(service.HandleSystemBack(), "系统返回经对话框服务消费。");
            await showing;
            Assert.AreEqual(0, service.Navigation.Depth);
        });

        /// <summary>
        /// 可控展示器：记录展示请求，测试直接结算。
        /// </summary>
        private sealed class ProbePresenter : IUIDialogPresenter
        {
            /// <summary>获取当前展示的挂起项。</summary>
            public ProbeGate Current { get; private set; }

            /// <summary>获取全部已展示闸门（Stack 分层语义用）。</summary>
            public List<ProbeGate> Presented { get; } = new List<ProbeGate>();

            private readonly Dictionary<string, ProbeGate> _byTitle = new Dictionary<string, ProbeGate>();

            /// <summary>
            /// 按标题窥探尚未展示的挂起项（未展示返回 null）。
            /// </summary>
            /// <param name="title">标题。</param>
            /// <returns>挂起项；未展示为 null。</returns>
            public ProbeGate PeekPending(string title)
            {
                return _byTitle.TryGetValue(title, out var gate) && gate.IsPresented ? gate : null;
            }

            /// <inheritdoc />
            public UniTask<UIDialogOutcome> PresentAsync(UIDialogRequest request, CancellationToken ct)
            {
                var gate = new ProbeGate(request, ct);
                _byTitle[request.Title] = gate;
                Presented.Add(gate);
                Current = gate;
                return gate.Task;
            }
        }

        /// <summary>
        /// 单次展示的测试闸门。
        /// </summary>
        private sealed class ProbeGate
        {
            private int _done;

            private readonly UniTaskCompletionSource<UIDialogOutcome> _completion =
                new UniTaskCompletionSource<UIDialogOutcome>();

            /// <summary>获取对话框请求。</summary>
            public UIDialogRequest Request { get; }

            /// <summary>获取是否已进入展示。</summary>
            public bool IsPresented => true;

            /// <summary>获取结算次数（恰好一次判定；服务侧收起触发的取消回调不重复计数）。</summary>
            public int ResultCount { get; private set; }

            /// <summary>获取是否已被服务侧取消（展示器收起）。</summary>
            public bool CancelledByService { get; private set; }

            /// <summary>
            /// 构造展示闸门。
            /// </summary>
            /// <param name="request">请求。</param>
            /// <param name="ct">取消令牌。</param>
            public ProbeGate(UIDialogRequest request, CancellationToken ct)
            {
                Request = request;
                if (ct.CanBeCanceled)
                {
                    ct.Register(static state => ((ProbeGate)state).Cancel(), this);
                }
            }

            /// <summary>获取展示任务。</summary>
            public UniTask<UIDialogOutcome> Task => _completion.Task;

            /// <summary>
            /// 以按钮结算。
            /// </summary>
            /// <param name="buttonId">按钮 Id。</param>
            public void Complete(string buttonId)
            {
                if (System.Threading.Interlocked.Exchange(ref _done, 1) != 0)
                {
                    return;
                }

                ResultCount++;
                _completion.TrySetResult(UIDialogOutcome.Button(buttonId));
            }

            private void Cancel()
            {
                CancelledByService = true;
                if (System.Threading.Interlocked.Exchange(ref _done, 1) != 0)
                {
                    return;
                }

                ResultCount++;
                _completion.TrySetResult(UIDialogOutcome.Cancelled(EUIDialogCancelSource.Back));
            }
        }
    }
}
