using Moirai.Atropos;
using NUnit.Framework;

namespace Service.Kernel
{
    /// <summary>
    /// 会话生命周期泄漏守卫：会话/世界拆除后不得残留作用域订阅、服务实例或主线程待执行任务。
    /// </summary>
    /// <remarks>
    /// 旧架构的“会话换代”＝默认世界销毁（<see cref="GameServices.Shutdown"/>）与播放期静态复位
    /// （<see cref="MainThreadDispatcher.ResetStatics"/> / <see cref="EventBus.ResetStaticsForPlayModeReset"/>）。
    /// </remarks>
    public sealed class SessionLifecycleLeakTests
    {
        private struct Ping : IGameEvent { }

        [SetUp]
        public void SetUp()
        {
            EventBus.ResetStaticsForPlayModeReset();
            GameServices.Shutdown();
        }

        [TearDown]
        public void TearDown()
        {
            EventBus.ResetStaticsForPlayModeReset();
            GameServices.Shutdown();
        }

        private sealed class ProbeService : ServiceBase
        {
            internal int InitCount;
            internal int ShutdownCount;

            protected override void OnInit() => InitCount++;
            protected override void OnShutdown() => ShutdownCount++;
        }

        [Test]
        public void Shutdown_DisposesDefaultWorld_ClearsScopedSubscriptions_AndAllowsRebuild()
        {
            ProbeService first = new ProbeService();
            GameServices.RegisterService(EServiceScopeKind.App, first);
            GameServices.Default.Initialize();

            int received = 0;
            EventDelegate<Ping> handler = (in Ping _) => received++;
            EventBus.SubscribeScoped<Ping>(EServiceScopeKind.Scene, handler);

            EventBus.Publish(new Ping());
            Assert.AreEqual(1, received, "前提：会话内作用域订阅照常派发");
            Assert.AreEqual(1, first.InitCount, "前提：服务已初始化");

            GameServices.Shutdown();

            Assert.AreEqual(1, first.ShutdownCount, "会话拆除必须驱动服务 OnShutdown 一次");
            Assert.IsFalse(GameServices.HasApp, "关闭后默认世界不得残留任何作用域");
            Assert.AreEqual(0, EventChannel<Ping>.Instance.SubscriberCount, "会话拆除后事件订阅计数必须归零");
            EventBus.Publish(new Ping());
            Assert.AreEqual(1, received, "会话拆除后作用域订阅必须清除，不得再派发");

            ProbeService second = new ProbeService();
            GameServices.RegisterService(EServiceScopeKind.App, second);
            GameServices.Default.Initialize();

            Assert.AreEqual(1, second.InitCount, "新会话服务可正常初始化");
            Assert.AreNotSame(first, second);
            Assert.IsTrue(GameServices.TryGetService<ProbeService>(out ProbeService resolved));
            Assert.AreSame(second, resolved, "新会话解析到的必须是新实例，不得残留旧会话的绑定");
        }

        [Test]
        public void MainThreadDispatcher_ResetStatics_ClearsPendingQueue()
        {
            int runs = 0;
            MainThreadDispatcher.Post(() => runs++);
            Assert.AreEqual(1, MainThreadDispatcher.PendingCount, "前提：任务已入队");

            MainThreadDispatcher.ResetStatics();

            Assert.AreEqual(0, MainThreadDispatcher.PendingCount, "播放期静态复位必须清空主线程待执行队列");
            MainThreadDispatcher.Pump();
            Assert.AreEqual(0, runs, "被丢弃的残留任务不得在复位后执行");
        }

        [Test]
        public void EventBus_ResetStaticsForPlayModeReset_ClearsAllSubscriptionKinds()
        {
            int plain = 0;
            int handleDelivered = 0;
            EventBus.Subscribe<Ping>((in Ping _) => plain++);
            EventBus.SubscribeWithHandle<Ping>((in Ping _) => handleDelivered++);

            EventBus.ResetStaticsForPlayModeReset();

            EventBus.Publish(new Ping());
            Assert.AreEqual(0, plain, "播放期复位必须清空普通订阅");
            Assert.AreEqual(0, handleDelivered, "播放期复位必须清空句柄订阅");
        }
    }
}
