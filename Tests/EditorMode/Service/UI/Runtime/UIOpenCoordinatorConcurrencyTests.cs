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
    /// 开窗协调器并发契约：同 Key 在途请求合并、参数类型校验、装载中关窗。
    /// </summary>
    public sealed class UIOpenCoordinatorConcurrencyTests
    {
        [SetUp]
        public void SetUp()
        {
            UIWindowRegistry.ResetForTests();
            UIRouteRegistry.ResetForTests();
        }

        /// <summary>
        /// 原名：并发同Key_首个仍在Loading_后续请求等待同一装载且只装载一次
        /// </summary>
        [UnityTest]
        public IEnumerator ConcurrentSameKey_FirstStillLoading_LaterWaitsSingleLoad() =>
            UniTask.ToCoroutine(async () =>
            {
                var backend = new UIConcurrencyTestSupport.GatedBackend();
                var service = UIConcurrencyTestSupport.Build(backend);
                var first = service.OpenAsync<UIConcurrencyTestSupport.RecordingWindow,
                    UIConcurrencyTestSupport.TestArgs>("concurrent", new UIConcurrencyTestSupport.TestArgs(1));
                await UniTask.Yield();
                Assert.AreEqual(1, backend.LoadCount);

                var second = service.OpenAsync<UIConcurrencyTestSupport.RecordingWindow,
                    UIConcurrencyTestSupport.TestArgs>("concurrent", new UIConcurrencyTestSupport.TestArgs(2));
                await UniTask.Yield();

                Assert.AreNotEqual(UniTaskStatus.Succeeded, second.Status,
                    "首个请求仍在装载时，后续同 Key 请求不得把 Loading 窗口当作已开启。");
                Assert.AreEqual(1, backend.LoadCount, "同 Key 并发只允许一次装载。");

                backend.Release();
                var (firstResult, secondResult) = await UniTask.WhenAll(first, second);
                Assert.IsTrue(firstResult.IsSuccess, firstResult.ErrorCode.ToString());
                Assert.IsTrue(secondResult.IsSuccess, secondResult.ErrorCode.ToString());
                Assert.AreSame(firstResult.Window, secondResult.Window);
                Assert.AreEqual(EUIWindowState.Opened, firstResult.Window.Runtime.State);
                Assert.AreEqual(2, ((UIConcurrencyTestSupport.RecordingWindow)firstResult.Window).Received,
                    "最后一个请求的参数覆盖先前载荷。");
            });

        /// <summary>
        /// 原名：装载超时_取消装载并按LoadFailed结算
        /// </summary>
        [UnityTest]
        public IEnumerator LoadTimeout_CancelsLoadAndSettlesAsLoadFailed() =>
            UniTask.ToCoroutine(async () =>
            {
                var backend = new UIConcurrencyTestSupport.GatedBackend();
                var service = UIConcurrencyTestSupport.Build(backend, 1f);
                ((IServiceLifecycle)service).Initialize();
                var opening = service.OpenAsync<UIConcurrencyTestSupport.RecordingWindow,
                    UIConcurrencyTestSupport.TestArgs>("load-timeout", new UIConcurrencyTestSupport.TestArgs(1));
                await UniTask.Yield();
                var loading = service.GetWindow("load-timeout");
                Assert.IsNotNull(loading);
                Assert.AreEqual(EUIWindowState.Loading, loading.Runtime.State);

                service.Tick(0f, 2f);

                var result = await opening;
                Assert.AreEqual(EUIErrorCode.LoadFailed, result.ErrorCode);
                Assert.IsFalse(service.HasWindow("load-timeout"));
                var window = (UIConcurrencyTestSupport.RecordingWindow)loading;
                Assert.AreEqual(1, window.OpenFailedCount);
            });

        /// <summary>
        /// 原名：Loading中请求Close_加载完成后不显示并完成清理
        /// </summary>
        [UnityTest]
        public IEnumerator CloseDuringLoading_HidesAfterLoadAndCleansUp() =>
            UniTask.ToCoroutine(async () =>
            {
                var backend = new UIConcurrencyTestSupport.GatedBackend();
                var service = UIConcurrencyTestSupport.Build(backend);
                var opening = service.OpenAsync<UIConcurrencyTestSupport.RecordingWindow,
                    UIConcurrencyTestSupport.TestArgs>("close-loading", new UIConcurrencyTestSupport.TestArgs(1));
                await UniTask.Yield();
                var loading = service.GetWindow("close-loading");
                Assert.IsNotNull(loading);
                Assert.AreEqual(EUIWindowState.Loading, loading.Runtime.State);

                var closing = service.CloseAsync(loading.Handle);
                backend.Release();
                var result = await opening;
                await closing;
                Assert.IsFalse(result.IsSuccess, "装载中被关闭的窗口不得以成功收尾。");
                Assert.IsFalse(service.HasWindow("close-loading"));
                var window = (UIConcurrencyTestSupport.RecordingWindow)loading;
                Assert.AreEqual(0, window.OpenedCount);
                Assert.AreEqual(1, window.OpenFailedCount);
            });
    }
}
