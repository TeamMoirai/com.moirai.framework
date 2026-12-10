using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Kernel
{
    /// <summary>
    /// 异步关闭的回调时序：在途操作排空后入队的主线程回调，必须先于服务的同步收尾派发。
    /// </summary>
    /// <remarks>
    /// 工作线程入队的主线程回调平时由 <see cref="MainThreadDispatcher"/> 的帧泵派发；排空完成即进入同步收尾的话，回调会落在服务关闭之后。 <br />
    /// 探针让异步阶段同步完成（回调确定还在队列里），不依赖帧泵与续体的先后。
    /// </remarks>
    public class AsyncShutdownCallbackFlushTests
    {
        /// <summary>
        /// 关闭期间在工作线程入队一条主线程回调、阶段随即同步完成的探针服务（无 <c>[Serializable]</c>，避免进 ProviderDropdown 候选）。
        /// </summary>
        private sealed class QueueingShutdownService : ServiceBase, IAsyncShutdownService
        {
            public int CallbackCount;
            public int CallbackCountAtSyncShutdown = -1;

            public UniTask OnShutdownAsync(CancellationToken cancellationToken)
            {
                using (var queued = new ManualResetEventSlim())
                {
                    Task.Run(() =>
                    {
                        MainThreadDispatcher.Send(this, self => self.CallbackCount++);
                        queued.Set();
                    });
                    queued.Wait();
                }

                return UniTask.CompletedTask;
            }

            protected override void OnShutdown()
            {
                CallbackCountAtSyncShutdown = CallbackCount;
            }
        }

        [UnityTest]
        public IEnumerator DisposeAsync_CallbackQueuedDuringShutdown_DispatchedBeforeSyncShutdown() => AsyncTestSupport.WaitForTask(async () =>
        {
            var world = new ServiceWorld();
            var service = new QueueingShutdownService();
            world.Register(EServiceScopeKind.App, service);
            world.Initialize();

            await world.DisposeAsync();

            Assert.AreEqual(1, service.CallbackCountAtSyncShutdown, "异步排空后入队的回调须在同步 OnShutdown 之前派发");
        });
    }
}
