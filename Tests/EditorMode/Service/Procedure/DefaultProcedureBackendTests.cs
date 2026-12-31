using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Procedure;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Service.Procedure
{
    /// <summary>
    /// 默认流程处理器（<see cref="DefaultProcedureBackend"/>）行为测试：生命周期时序、切换语义、重入深度防护、运行中重初始化防护、切换历史与广播、重启链路、外观未就绪诊断。
    /// </summary>
    /// <remarks>处理器级用例直接构造（与 <c>DefaultTimerHandlerTests</c> 同约定）； <br />
    /// 外观级用例经 <c>ProcedureService.Backend</c> 属性注入真实链路（setter 同步 Internal_Init，无需拉起服务世界）。</remarks>
    [TestFixture]
    public sealed class DefaultProcedureBackendTests
    {
        #region 测试桩 [TEST PROBES]

        /// <summary>
        /// 生命周期探针流程——记录回调次序，支持经钩子注入 OnEnter 内切换。
        /// </summary>
        private class ProbeProcedure : ProcedureBase
        {
            public readonly List<string> Log = new List<string>();
            public Action OnEnterHook;
            public Action OnLeaveHook;
            public Action OnDestroyHook;

            public void ForceChangeState<T>() where T : ProcedureBase => ChangeState<T>();

            protected internal override void OnInit() => Log.Add("Init");

            protected internal override void OnEnter()
            {
                Log.Add("Enter");
                OnEnterHook?.Invoke();
            }

            protected internal override void OnUpdate(float elapseSeconds, float realElapseSeconds) => Log.Add("Update");

            protected internal override void OnLeave(bool isShutdown)
            {
                Log.Add(isShutdown ? "Leave:Shutdown" : "Leave");
                OnLeaveHook?.Invoke();
            }

            protected internal override void OnDestroy()
            {
                Log.Add("Destroy");
                OnDestroyHook?.Invoke();
            }
        }

        private sealed class ProbeA : ProbeProcedure { }

        private sealed class ProbeB : ProbeProcedure { }

        #endregion

        private DefaultProcedureBackend _handler;
        private ProbeA _a;
        private ProbeB _b;

        [SetUp]
        public void SetUp()
        {
            _handler = new DefaultProcedureBackend();
            ((Moirai.Atropos.IServiceLifecycle)_handler).Initialize();
            _a = new ProbeA();
            _b = new ProbeB();
        }

        [TearDown]
        public void TearDown()
        {
            ((Moirai.Atropos.IServiceLifecycle)_handler).Destroy();
        }

        #region 初始化 [INITIALIZE]

        [Test]
        public void Initialize_RegistersAndInitsProcedures()
        {
            _handler.Initialize(_a, _b);

            Assert.AreEqual(2, _handler.Procedures.Count);
            CollectionAssert.AreEquivalent(new[] { "Init" }, _a.Log);
            Assert.IsNull(_handler.CurrentProcedure);
            Assert.AreEqual(0, _handler.TransitionHistory.Count);
        }

        #endregion

        #region 启动与轮询 [START & TICK]

        #endregion

        #region 切换 [CHANGE STATE]

        [Test]
        public void ChangeState_LeavesEntersAndRecordsHistory()
        {
            _handler.Initialize(_a, _b);
            _handler.StartProcedure(typeof(ProbeA));
            _handler.Tick(2f, 2f);

            _handler.ChangeState(typeof(ProbeB));

            Assert.AreSame(_b, _handler.CurrentProcedure);
            Assert.AreEqual(0f, _handler.CurrentProcedureTime, 0.001f);
            Assert.AreEqual(new[] { "Init", "Enter", "Update", "Leave" }, _a.Log);
            Assert.AreEqual(new[] { "Init", "Enter" }, _b.Log);

            var history = _handler.TransitionHistory;
            Assert.AreEqual(2, history.Count);
            Assert.AreEqual(ProcedureTransitionKind.Start, history[0].Kind);
            Assert.IsNull(history[0].From);
            Assert.AreSame(_a, history[0].To);
            Assert.AreEqual(ProcedureTransitionKind.Change, history[1].Kind);
            Assert.AreSame(_a, history[1].From);
            Assert.AreSame(_b, history[1].To);
            Assert.AreEqual(2f, history[1].FromElapsed, 0.001f);
        }

        [Test]
        public void ChangeState_MutualOnEnterLoop_FailsFastInsteadOfStackOverflow()
        {
            _a.OnEnterHook = () => _handler.ChangeState(typeof(ProbeB));
            _b.OnEnterHook = () => _handler.ChangeState(typeof(ProbeA));
            _handler.Initialize(_a, _b);

            Assert.Throws<GameException>(() => _handler.StartProcedure(typeof(ProbeA)));
        }

        #endregion

        #region 关停与重启 [SHUTDOWN & RESTART]

        [Test]
        public void Shutdown_LeavesWithShutdownFlagDestroysAllAndKeepsHistory()
        {
            _handler.Initialize(_a, _b);
            _handler.StartProcedure(typeof(ProbeA));

            ((Moirai.Atropos.IServiceLifecycle)_handler).Destroy();

            Assert.AreEqual(new[] { "Init", "Enter", "Leave:Shutdown", "Destroy" }, _a.Log);
            Assert.AreEqual(new[] { "Init", "Destroy" }, _b.Log);
            Assert.IsEmpty(_handler.Procedures);
            Assert.Throws<GameException>(() => _ = _handler.CurrentProcedure);

            // 关停记录保留供事后诊断，重新 Initialize 时才清空
            var history = _handler.TransitionHistory;
            Assert.AreEqual(2, history.Count);
            Assert.AreEqual(ProcedureTransitionKind.Shutdown, history[1].Kind);
            Assert.IsNull(history[1].To);
        }

        #endregion

        #region 查询 [QUERIES]

        #endregion

        #region 外观级 [FACADE]

        // 经生成的 Internal_PeekBackend / Internal_UseBackend 存取，实现与执行顺序无关的静态态隔离，
        // 避免直接赋值 Handler 后无法复原未就绪态而破坏 ServiceContractTests 的降级契约断言

        [Test]
        public void Facade_ProcedureChanged_BroadcastsAndIsolatesSubscriberExceptions()
        {
            var savedHandler = ProcedureService.Internal_PeekBackend();
            var handler = new DefaultProcedureBackend();
            int fired = 0;
            ProcedureTransitionRecord lastRecord = default;
            Action<ProcedureTransitionRecord> throwingSubscriber =
                _ => throw new InvalidOperationException("boom");
            Action<ProcedureTransitionRecord> countingSubscriber = record =>
            {
                fired++;
                lastRecord = record;
            };

            try
            {
                // 经真实 setter 链路注入（Internal_Init + CAS 交换）
                // 生成的 setter 现在带容器注册副作用（RegisterRuntime → OnInit 编排），测试沙盒不得走它：
                // 直驱初始化 + 无注册语义的槽位换入，与旧 setter 语义（Internal_Init + CAS 交换）一致
                ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();
                ProcedureService.Internal_UseBackend(handler);

                // 事件挂在契约实例上：处理器绑入 App 作用域后才能经 GameApp.Procedure 取到
                GameApp.Procedure.onProcedureChanged += throwingSubscriber;
                GameApp.Procedure.onProcedureChanged += countingSubscriber;

                var a = new ProbeA();
                var b = new ProbeB();
                GameApp.Procedure.Initialize(a, b);

                // 订阅者抛异常被隔离后转 Error 日志 ×2（启动广播 + 切换广播各一次）
                ExpectErrorLogForUtf();
                ExpectErrorLogForUtf();

                GameApp.Procedure.StartProcedure(typeof(ProbeA));

                Assert.AreEqual(1, fired);
                Assert.AreEqual(ProcedureTransitionKind.Start, lastRecord.Kind);
                Assert.IsNull(lastRecord.From);

                GameApp.Procedure.ChangeState(typeof(ProbeB));

                // 抛异常的订阅者既未中断广播链，也未中断状态机切换
                Assert.AreEqual(2, fired);
                Assert.AreEqual(ProcedureTransitionKind.Change, lastRecord.Kind);
                Assert.AreEqual(typeof(ProbeB), GameApp.Procedure.CurrentProcedure.GetType());
                Assert.AreEqual(2, GameApp.Procedure.TransitionHistory.Count);
            }
            finally
            {
                GameApp.Procedure.onProcedureChanged -= throwingSubscriber;
                GameApp.Procedure.onProcedureChanged -= countingSubscriber;
                ((Moirai.Atropos.IServiceLifecycle)handler).Destroy();
                ProcedureService.Internal_UseBackend(savedHandler);
            }
        }

        [Test]
        public void Facade_WhenHandlerNotReady_AccessorThrowsInvalidOperation()
        {
            var savedHandler = ProcedureService.Internal_PeekBackend();

            try
            {
                // 强制未就绪态：GameApp 访问器不做懒装配与逐方法降级，未绑定即抛 InvalidOperationException；
                // 容错读取走 TryGet / IsAvailable
                ProcedureService.Internal_UseBackend(null);
                Assert.IsFalse(GameApp.IsAvailable<IProcedureService>());
                Assert.IsFalse(GameApp.TryGet<IProcedureService>(out _));
                Assert.Throws<InvalidOperationException>(() => GameApp.Procedure.Initialize(_a, _b));
                Assert.Throws<InvalidOperationException>(() => GameApp.Procedure.StartProcedure(typeof(ProbeA)));
                Assert.Throws<InvalidOperationException>(() => GameApp.Procedure.ChangeState<ProbeB>());
            }
            finally
            {
                ProcedureService.Internal_UseBackend(savedHandler);
            }
        }

        #endregion

        #region 异常容错 [EXCEPTION RESILIENCE]

        /// <summary>
        /// 为随后一条 Error 日志声明 UTF 预期（判定收在 <see cref="UtfLogExpect"/>：当前处理器对 UTF 不可见时不声明）。
        /// </summary>
        private static void ExpectErrorLogForUtf()
        {
            UtfLogExpect.Error();
        }

        [Test]
        public void Shutdown_IsolatesLeaveAndDestroyExceptions()
        {
            _a.OnLeaveHook = () => throw new InvalidOperationException("leave boom");
            _a.OnDestroyHook = () => throw new InvalidOperationException("destroy boom a");
            _b.OnDestroyHook = () => throw new InvalidOperationException("destroy boom b");
            _handler.Initialize(_a, _b);
            _handler.StartProcedure(typeof(ProbeA));

            // 三条 Error：OnLeave(关停) ×1 + OnDestroy ×2——均被隔离，不阻断关停收尾
            ExpectErrorLogForUtf();
            ExpectErrorLogForUtf();
            ExpectErrorLogForUtf();

            Assert.DoesNotThrow(() => ((Moirai.Atropos.IServiceLifecycle)_handler).Destroy());

            Assert.AreEqual(new[] { "Init", "Enter", "Leave:Shutdown", "Destroy" }, _a.Log);
            Assert.AreEqual(new[] { "Init", "Destroy" }, _b.Log);
            Assert.IsFalse(_handler.IsStateReady);

            // 关停记录在 finally 保证下仍写入
            var history = _handler.TransitionHistory;
            Assert.AreEqual(2, history.Count);
            Assert.AreEqual(ProcedureTransitionKind.Shutdown, history[1].Kind);
            Assert.AreSame(_a, history[1].From);
            Assert.IsNull(history[1].To);
        }

        [Test]
        public void ChangeState_OnEnterThrows_RollsBackToPreviousProcedure()
        {
            _handler.Initialize(_a, _b);
            _handler.StartProcedure(typeof(ProbeA));
            _handler.Tick(2f, 2f);
            _b.OnEnterHook = () => throw new InvalidOperationException("enter boom");

            Assert.Throws<InvalidOperationException>(() => _handler.ChangeState(typeof(ProbeB)));

            // 回滚到切出流程：恢复完整进入态与驻留时长，失败切换不留痕
            Assert.AreSame(_a, _handler.CurrentProcedure);
            Assert.AreEqual(2f, _handler.CurrentProcedureTime, 0.001f);
            Assert.AreEqual(1, _handler.TransitionHistory.Count);

            // 回滚后状态机仍可正常切换
            _b.OnEnterHook = null;
            _handler.ChangeState(typeof(ProbeB));
            Assert.AreSame(_b, _handler.CurrentProcedure);
        }

        #endregion
    }
}
