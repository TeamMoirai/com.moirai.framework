using System.Collections;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine.TestTools;
using System.Threading;

namespace Kernel
{
    /// <summary>
    /// 延迟异步关闭契约：轮询迭代中触发的关闭必须保留异步排空语义，并发关闭必须合并为同一轮。
    /// </summary>
    public class DeferredAsyncShutdownTests
    {
        /// <summary>
        /// 在 Tick 内触发世界关闭的服务，记录异步/同步阶段是否走到。
        /// </summary>
        private sealed class TickTriggeredShutdownService : ServiceBase, IServiceTickable, IAsyncShutdownService
        {
            private readonly ServiceWorld _world;
            private bool _disposeTriggered;

            public UniTask DisposeTask;
            public bool AsyncShutdownRan;
            public bool SyncShutdownRan;

            public TickTriggeredShutdownService(ServiceWorld world)
            {
                _world = world;
            }

            public void Tick(float elapseSeconds, float realElapseSeconds)
            {
                if (_disposeTriggered) return;
                _disposeTriggered = true;
                DisposeTask = _world.DisposeAsync();
            }

            public UniTask OnShutdownAsync(CancellationToken cancellationToken)
            {
                AsyncShutdownRan = true;
                return UniTask.CompletedTask;
            }

            protected override void OnShutdown()
            {
                SyncShutdownRan = true;
            }
        }

        /// <summary>
        /// 异步关闭被闸门挂起的服务，用于观察并发关闭是否重复排空。
        /// </summary>
        private sealed class GatedShutdownService : ServiceBase, IAsyncShutdownService
        {
            private readonly UniTaskCompletionSource _gate = new UniTaskCompletionSource();

            public int AsyncShutdownCalls;

            public void Release() => _gate.TrySetResult();

            public UniTask OnShutdownAsync(CancellationToken cancellationToken)
            {
                AsyncShutdownCalls++;
                return _gate.Task;
            }
        }

        [UnityTest]
        public IEnumerator DisposeAsync_FromTick_ExecutesAsyncShutdownPhase() => AsyncTestSupport.WaitForTask(async () =>
        {
            var world = new ServiceWorld();
            var service = new TickTriggeredShutdownService(world);
            world.Register(EServiceScopeKind.App, service);
            world.Initialize();

            world.Tick(0.016f, 0.016f);
            await service.DisposeTask;

            Assert.IsTrue(service.AsyncShutdownRan, "迭代中触发的异步关闭必须在帧末执行 OnShutdownAsync");
            Assert.IsTrue(service.SyncShutdownRan, "异步排空后仍须执行同步 OnShutdown 兜底");
        });

        [UnityTest]
        public IEnumerator ConcurrentShutdownAsync_WaitsForSameDrain() => AsyncTestSupport.WaitForTask(async () =>
        {
            GameServices.Shutdown();
            var service = new GatedShutdownService();
            GameServices.RegisterService(EServiceScopeKind.App, service);
            GameServices.Default.Initialize();

            var first = GameServices.ShutdownAsync();
            var second = GameServices.ShutdownAsync();

            Assert.IsFalse(first.GetAwaiter().IsCompleted, "首个关闭须等待在途排空");
            Assert.IsFalse(second.GetAwaiter().IsCompleted, "并发关闭须等待同一轮排空，不得立即完成");

            service.Release();
            await UniTask.WhenAll(first, second);

            Assert.AreEqual(1, service.AsyncShutdownCalls, "同一轮关闭只排空一次");
        });
    }
}
