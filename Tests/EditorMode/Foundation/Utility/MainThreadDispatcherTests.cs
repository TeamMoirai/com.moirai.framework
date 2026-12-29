using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Moirai.Atropos.LogSink;

namespace Foundation.Utility
{
    /// <summary>
    /// <see cref="MainThreadDispatcher"/> 静态核心的 EditMode 单元测试。
    /// </summary>
    /// <remarks>
    /// 通过内部 API（<c>InternalsVisibleTo</c>）直接驱动 <c>Pump</c>，不依赖实例生命周期。 <br />
    /// 告警内容断言经 <see cref="LogUtility.onMessageLogged"/> 捕获（与处理器无关）；UTF 消噪经 <c>UtfLogExpect</c> 统一声明。
    /// </remarks>
    [TestFixture]
    public class MainThreadDispatcherTests
    {
        private List<(ELogLevel Level, string Message)> _logs;
        private Action<ELogLevel, string, Exception> _logCallback;

        [SetUp]
        public void SetUp()
        {
            MainThreadDispatcher.ResetStatics();

            _logs = new List<(ELogLevel, string)>();
            _logCallback = (level, message, _) => _logs.Add((level, message));
            LogUtility.onMessageLogged += _logCallback;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= _logCallback;
            // 恢复可用状态，避免 BeginShutdown 测试污染后续测试
            MainThreadDispatcher.ResetStatics();
        }

        private int CountLogCaptured(ELogLevel level, string fragment)
        {
            int count = 0;
            for (int i = 0; i < _logs.Count; i++)
            {
                if (_logs[i].Level == level && _logs[i].Message.Contains(fragment, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        #region 基础执行 [Basic Execution]

        [Test]
        public void Post_ThenPump_ExecutesActionExactlyOnce()
        {
            int executed = 0;
            MainThreadDispatcher.Post(() => Interlocked.Increment(ref executed));

            Assert.AreEqual(0, executed, "Pump 前不应执行");
            Assert.AreEqual(1, MainThreadDispatcher.PendingCount);

            MainThreadDispatcher.Pump();

            Assert.AreEqual(1, executed);
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount);
        }







        #endregion

        #region 冲刷 [Flush]



        #endregion

        #region 异常分级 [Exception Policy]

        [Test]
        public void Pump_ExceptionInAction_RethrowsInEditor_NextPumpStillRunsSubsequentActions()
        {
            // Pump 异常路径经 LogUtility 的 Fatal(ex) → Debug.LogException（LogType.Exception）
            UtfLogExpect.Exception();

            int afterCount = 0;
            MainThreadDispatcher.Post(() => throw new InvalidOperationException("boom"));
            MainThreadDispatcher.Post(() => afterCount++);

            // 编辑器（开发档）fail-fast：Fatal 后上抛中止本次泵——与 PlayerLoopDriver.DriveUpdate 的订户策略同构
            Assert.Throws<InvalidOperationException>(() => MainThreadDispatcher.Pump());
            Assert.AreEqual(0, afterCount, "上抛中止本次泵，后续任务推迟到下次泵");

            // 毒任务已随上抛消费（先出队后执行），不阻塞后续泵
            MainThreadDispatcher.Pump();
            Assert.AreEqual(1, afterCount, "后续任务在下次泵照常执行");
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount);
        }

        [Test]
        public void PostAsync_ExceptionPropagatesToAwaiter()
        {
            // throw lambda 无法推断返回类型，需显式目标类型以消除重载歧义
            Func<int> thrower = () => throw new DivideByZeroException();
            UniTask<int> task = MainThreadDispatcher.PostAsync(thrower);

            MainThreadDispatcher.Pump();

            // 经 async lambda 断言会被 Task 基础设施包装，同步 GetResult 暴露原始异常类型
            Assert.Throws<DivideByZeroException>(() => task.GetAwaiter().GetResult());
        }



        #endregion

        #region 异步结果 [Async Results]





        #endregion

        #region 快速路径 [Fast Path]

        [Test]
        public void Send_OnMainThread_ExecutesImmediatelyWithoutQueueing()
        {
            int executed = 0;
            MainThreadDispatcher.Send(() => executed++);

            Assert.AreEqual(1, executed);
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount);
        }

        [Test]
        public void Send_FromBackgroundThread_FallsBackToQueue()
        {
            int executed = 0;
            var worker = Task.Run(() => MainThreadDispatcher.Send(() => Interlocked.Increment(ref executed)));

            Assert.IsTrue(worker.Wait(2000));
            Assert.AreEqual(0, executed, "后台线程 Send 不应同步执行");
            Assert.AreEqual(1, MainThreadDispatcher.PendingCount);

            MainThreadDispatcher.Pump();
            Assert.AreEqual(1, executed);
        }



        #endregion

        #region 参数校验 [Argument Validation]





        #endregion

        #region 关闭语义 [Shutdown Semantics]

        [Test]
        public void BeginShutdown_DrainsPendingOnMainThread_ActionsExecuteInsteadOfDropped()
        {
            // 排水中的毒任务经 Fatal 记录后收敛，不截断停机收尾
            UtfLogExpect.Exception();

            int executed = 0;
            MainThreadDispatcher.Post(() => executed++);
            MainThreadDispatcher.Post(() => throw new InvalidOperationException("drain boom"));
            MainThreadDispatcher.Post(() => executed++);

            MainThreadDispatcher.BeginShutdown();

            Assert.AreEqual(2, executed, "主线程停机应优雅排水：已入队任务内联执行而非丢弃（毒任务不截断排水）");
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount);
            Assert.AreEqual(0, CountLogCaptured(ELogLevel.Warning, "pending action(s) dropped"), "主线程停机不应有丢弃告警");
        }


        [Test]
        public void Post_AfterShutdown_RejectedWithWarningAndNeverExecuted()
        {
            MainThreadDispatcher.BeginShutdown(); // 空队列关闭：静默，不告警
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount);

            UtfLogExpect.Warning();
            int executed = 0;
            MainThreadDispatcher.Post(() => executed++);

            MainThreadDispatcher.Pump();
            Assert.AreEqual(0, executed, "关闭后的入队应被拒绝");
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Warning, "rejected"), "拒绝入队应告警一次");
        }




        #endregion

        #region 可等待操作的停机与取消语义 [Awaitable Shutdown/Cancellation]





        [Test]
        public void PostAsync_CancelWhileQueued_SkipsExecutionAndCancelsTask()
        {
            using var cts = new CancellationTokenSource();

            int executed = 0;
            UniTask<int> task = MainThreadDispatcher.PostAsync(() => executed++, cts.Token);

            cts.Cancel(); // 仍在队列中时取消

            MainThreadDispatcher.Pump();

            Assert.AreEqual(UniTaskStatus.Canceled, task.Status);
            Assert.AreEqual(0, executed, "队列中被取消的任务不应执行");
            Assert.AreEqual(0, MainThreadDispatcher.PendingAwaiterCount, "取消后应移出注册表");
        }






        /// <summary>
        /// EditMode 无 SynchronizationContext：UniTask/Task 续体落线程池必败（NUnit 报 non-void return value 或主线程违例）。
        /// 统一经 <c>[UnityTest]</c> 协程泵 <c>UniTask.ToCoroutine</c> 执行 async 主体；断言异常原样上抛。
        /// </summary>

        [Test]
        public void PostAsync_AsyncFunc_SyncThrow_FaultsTask_NeverStaysPending()
        {
            // async 方法体内的用户 try/catch 覆盖同步前缀（状态机首个 MoveNext 同步执行 try 块），
            // 异常经 catch 写入完成源 —— async void 的 SyncContext 逃逸仅发生在未被任何用户 catch 捕获时。
            Func<UniTask> syncThrower = () => throw new InvalidOperationException("sync boom");
            UniTask task = MainThreadDispatcher.PostAsync(syncThrower);

            MainThreadDispatcher.Pump();

            Assert.AreEqual(UniTaskStatus.Faulted, task.Status, "同步抛出的异常必须写入完成源，任务不得永久 Pending");
            Assert.Throws<InvalidOperationException>(() => task.GetAwaiter().GetResult());
            Assert.AreEqual(0, MainThreadDispatcher.PendingAwaiterCount, "finally 应清理注册表");
        }


        #endregion

        #region 背压 [Backpressure]



        #endregion
    }
}
