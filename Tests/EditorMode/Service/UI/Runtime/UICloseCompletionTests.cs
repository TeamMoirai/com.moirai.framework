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
    /// 关窗完成语义契约：关窗任务返回即窗口已终止；重复关闭共享结果；调用方取消不撤销已提交清理。
    /// </summary>
    public sealed class UICloseCompletionTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
            UIRouteRegistry.ResetForTests();
        }

        [UnityTest]
        public IEnumerator CloseAsync_带转场_任务返回时窗口已完成终止() => UniTask.ToCoroutine(async () =>
        {
            var (service, window, transition) = await OpenWithTransitionAsync();

            var closing = service.CloseAsync(window.Handle);
            transition.FinishClose();
            await closing;

            Assert.AreEqual(EUIWindowState.Destroyed, window.Runtime.State);
            Assert.IsFalse(service.HasWindow("close"));
            Assert.AreEqual(1, window.DestroyedCount);
            Assert.AreEqual(1, transition.ClosePlayCount);
        });

        [UnityTest]
        public IEnumerator 重复Close同一句柄_转场期间_不抛异常且生命周期只执行一次() =>
            UniTask.ToCoroutine(async () =>
            {
                var (service, window, transition) = await OpenWithTransitionAsync();

                var first = service.CloseAsync(window.Handle);
                await UniTask.Yield();
                var second = service.CloseAsync(window.Handle);
                await UniTask.Yield();
                Assert.AreEqual(1, window.ClosingCount, "转场期间的重复关闭不得重入 OnClosing。");

                transition.FinishClose();
                await UniTask.WhenAll(first, second);

                Assert.AreEqual(1, window.ClosingCount);
                Assert.AreEqual(1, window.DestroyedCount);
                Assert.AreEqual(EUIWindowState.Destroyed, window.Runtime.State);
                Assert.IsFalse(service.HasWindow("close"));
            });

        [UnityTest]
        public IEnumerator CloseAsync_转场期间调用方取消_仍清理到Destroyed() => UniTask.ToCoroutine(async () =>
        {
            var (service, window, transition) = await OpenWithTransitionAsync();
            var cts = new CancellationTokenSource();

            var closing = service.CloseAsync(window.Handle, default, cts.Token);
            await UniTask.Yield();
            cts.Cancel();
            await UniTask.Yield();
            transition.FinishClose();
            await closing;

            Assert.AreEqual(EUIWindowState.Destroyed, window.Runtime.State);
            Assert.IsFalse(service.HasWindow("close"));
        });

        [UnityTest]
        public IEnumerator 旧Generation关闭_不影响新实例() => UniTask.ToCoroutine(async () =>
        {
            var service = UIConcurrencyTestSupport.Build(new UIFakeBackend(null));
            var oldOpen = await service.OpenAsync<UIConcurrencyTestSupport.RecordingWindow,
                UIConcurrencyTestSupport.TestArgs>("generation", new UIConcurrencyTestSupport.TestArgs(1));
            await service.CloseAsync(oldOpen.WindowHandle);
            var newOpen = await service.OpenAsync<UIConcurrencyTestSupport.RecordingWindow,
                UIConcurrencyTestSupport.TestArgs>("generation", new UIConcurrencyTestSupport.TestArgs(2));
            Assert.IsTrue(newOpen.IsSuccess);
            var newWindow = (UIConcurrencyTestSupport.RecordingWindow)newOpen.Window;

            await service.CloseAsync(oldOpen.WindowHandle);

            Assert.IsTrue(service.HasWindow("generation"));
            Assert.AreEqual(EUIWindowState.Opened, newWindow.Runtime.State);
            Assert.AreEqual(0, newWindow.ClosingCount);
            Assert.AreEqual(0, newWindow.DestroyedCount);
        });

        /// <summary>
        /// 打开一个带可控关窗转场的记录窗口。
        /// </summary>
        private static async UniTask<(DefaultUIBackend, UIConcurrencyTestSupport.RecordingWindow,
            UIConcurrencyTestSupport.ProbeTransition)> OpenWithTransitionAsync()
        {
            var service = UIConcurrencyTestSupport.Build(new UIFakeBackend(null));
            var open = await service.OpenAsync<UIConcurrencyTestSupport.RecordingWindow,
                UIConcurrencyTestSupport.TestArgs>("close", new UIConcurrencyTestSupport.TestArgs(1));
            Assert.IsTrue(open.IsSuccess, open.ErrorCode.ToString());
            var window = (UIConcurrencyTestSupport.RecordingWindow)open.Window;
            var transition = new UIConcurrencyTestSupport.ProbeTransition();
            window.Transition = transition;
            return (service, window, transition);
        }
    }
}
