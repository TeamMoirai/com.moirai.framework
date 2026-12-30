using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Moirai.Atropos.Tests.EditorMode.Service.Kernel
{
    /// <summary>
    /// EventBus 行为契约：订阅/发布/退订/发布期安全/作用域订阅/异常隔离。
    /// </summary>
    public sealed class EventBusTests
    {
        [SetUp]
        public void SetUp()
        {
            EventBus.ResetStaticsForPlayModeReset();
            MainThreadDispatcher.ResetStatics();
            // 作用域订阅台账随世界实例化：每个用例从全新默认世界开始，防跨用例台账残留
            GameServices.Shutdown();
        }

        [TearDown]
        public void TearDown()
        {
            EventBus.ResetStaticsForPlayModeReset();
            MainThreadDispatcher.ResetStatics();
        }

        public struct Ping : IGameEvent { public int Value; }
        public struct Noop : IGameEvent { }

        [Test]
        public void Publish_ReachesSubscriber_InOrder()
        {
            var received = new List<int>();
            EventBus.Subscribe<Ping>((in Ping evt) => received.Add(evt.Value));

            EventBus.Publish(new Ping { Value = 1 });
            EventBus.Publish(new Ping { Value = 2 });

            Assert.AreEqual(new[] { 1, 2 }, received.ToArray(), "订阅者按发布序收到全部事件");
        }

        [Test]
        public void HandlerException_FollowsDispatchPolicy()
        {
            var received = 0;
            EventBus.Subscribe<Ping>((in Ping _) => throw new InvalidOperationException("故意异常"));
            EventBus.Subscribe<Ping>((in Ping _) => received++);

            // 异常分级与 EventDispatchPolicy 同口径：开发期（Editor/DevBuild）RETHROW 上抛快速失败；发布期逐回调隔离
            if (EventDispatchPolicy.RethrowDispatchExceptions)
            {
                Assert.Throws<InvalidOperationException>(() => EventBus.Publish(new Ping()),
                    "RETHROW 门控开：回调异常直接上抛（调试器断在抛点）");
            }
            else
            {
                UtfLogExpect.Exception();
                Assert.DoesNotThrow(() => EventBus.Publish(new Ping()),
                    "RETHROW 门控关：发布期逐回调隔离，不得中断其他订阅者");
                Assert.AreEqual(1, received, "异常回调之后的订阅者照常收到事件");
            }
        }

        [Test]
        public void ReentrantPublish_UsesIsolatedSnapshot_OuterDispatchIntact()
        {
            var log = new List<string>();
            EventBus.Subscribe<Ping>((in Ping evt) =>
            {
                log.Add("A" + evt.Value);
                if (evt.Value == 1) EventBus.Publish(new Ping { Value = 2 });
            });
            EventBus.Subscribe<Ping>((in Ping evt) => log.Add("B" + evt.Value));
            EventBus.Subscribe<Ping>((in Ping evt) => log.Add("C" + evt.Value));

            EventBus.Publish(new Ping { Value = 1 });

            Assert.AreEqual(new[] { "A1", "A2", "B2", "C2", "B1", "C1" }, log.ToArray(),
                "重入发布使用独立局部快照，不得覆盖外层尚未派发的回调");

            log.Clear();
            EventBus.Publish(new Ping { Value = 3 });
            Assert.AreEqual(new[] { "A3", "B3", "C3" }, log.ToArray(),
                "共享快照缓存不应被内层重入缩小或污染");
        }

        #region 作用域订阅 [SCOPED SUBSCRIPTIONS]

        [Test]
        public void SubscribeScoped_ClearedWhenScopeShutsDown()
        {
            var sceneReceived = 0;
            var appReceived = 0;
            EventDelegate<Ping> sceneHandler = (in Ping _) => sceneReceived++;
            EventDelegate<Ping> appHandler = (in Ping _) => appReceived++;

            EventBus.SubscribeScoped<Ping>(EServiceScopeKind.Scene, sceneHandler);
            EventBus.Subscribe<Ping>(appHandler);

            EventBus.Publish(new Ping());
            Assert.AreEqual(1, sceneReceived, "作用域关停前订阅照常派发");
            Assert.AreEqual(1, appReceived);

            // 台账随默认世界实例化，默认世界关停 Scene 清掉本世界登记的订阅
            GameServices.Default.ShutdownScope(EServiceScopeKind.Scene);

            EventBus.Publish(new Ping());
            Assert.AreEqual(1, sceneReceived, "作用域关停后登记订阅被批量退订");
            Assert.AreEqual(2, appReceived, "未登记订阅不受作用域关停影响");
        }

        #endregion

        #region 编辑器诊断钩子（参数快照 / 重播）[EDITOR DIAGNOSTICS]

        #endregion

        #region Queued 派发语义 [QUEUED DISPATCH]

        [Test]
        public void Publish_QueuedFromBackgroundThread_ExecutesOnMainThreadAtPump()
        {
            int callbackThread = -1;
            int callbackValue = 0;
            EventBus.Subscribe<Ping>((in Ping evt) =>
            {
                callbackThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
                callbackValue = evt.Value;
            });

            var worker = new System.Threading.Thread(() => EventBus.Publish(new Ping { Value = 7 }, EDispatchMode.Queued));
            worker.Start();
            worker.Join();

            Assert.AreEqual(0, callbackValue, "后台线程调用 Queued 发布本身不得直接触发回调");
            MainThreadDispatcher.Pump();
            Assert.AreEqual(7, callbackValue);
            Assert.AreEqual(System.Threading.Thread.CurrentThread.ManagedThreadId, callbackThread,
                "后台入队的事件须在主线程泵送执行");
        }

        #endregion
    }
}
