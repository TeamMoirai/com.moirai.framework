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
using static Moirai.Atropos.LogHandler;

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

        [Test]
        public void Post_ExecutesInFifoOrder()
        {
            var order = new List<int>();
            MainThreadDispatcher.Post(() => order.Add(1));
            MainThreadDispatcher.Post(() => order.Add(2));
            MainThreadDispatcher.Post(() => order.Add(3));

            MainThreadDispatcher.Pump();

            Assert.AreEqual(new[] { 1, 2, 3 }, order);
        }

        [Test]
        public void IsMainThread_TrueInEditModeTest()
        {
            Assert.IsTrue(MainThreadDispatcher.IsMainThread, "EditMode 测试运行在编辑器主线程");
        }

        [Test]
        public void Post_FromBackgroundThread_EnqueuesSafely()
        {
            int executed = 0;
            bool isMainThreadInView = true;

            var worker = Task.Run(() =>
            {
                isMainThreadInView = MainThreadDispatcher.IsMainThread;
                MainThreadDispatcher.Post(() => Interlocked.Increment(ref executed));
            });

            Assert.IsTrue(worker.Wait(2000), "后台入队不应阻塞");
            Assert.IsFalse(isMainThreadInView, "工作线程不应被判定为主线程");
            Assert.AreEqual(1, MainThreadDispatcher.PendingCount, "后台线程入队应成功且无需锁竞争");

            MainThreadDispatcher.Pump();
            Assert.AreEqual(1, executed);
        }

        [Test]
        public void Post_TState_DeliversExactStateExactlyOnce()
        {
            string received = null;
            MainThreadDispatcher.Post("payload-42", state => received = state);

            Assert.IsNull(received, "Pump 前不应执行");
            Assert.AreEqual(1, MainThreadDispatcher.PendingCount);

            MainThreadDispatcher.Pump();

            Assert.AreEqual("payload-42", received, "状态化入队必须原样交付状态");
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount);
        }

        [Test]
        public void Post_TState_RepeatedPosts_ReusePooledWorkItems()
        {
            int sum = 0;
            for (int i = 0; i < 64; i++)
            {
                MainThreadDispatcher.Post(i, state => sum += state);
            }

            MainThreadDispatcher.Pump();

            Assert.AreEqual(63 * 64 / 2, sum, "池化工作项复用不得串扰状态（0..63 求和）");
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount);

            // 复用后再投仍正确（工作项清场彻底）
            int second = -1;
            MainThreadDispatcher.Post(7, state => second = state);
            MainThreadDispatcher.Pump();
            Assert.AreEqual(7, second);
        }

        [Test]
        public void Post_TState_NullAction_Throws()
        {
            Assert.Throws<System.ArgumentNullException>(() => MainThreadDispatcher.Post<int>(1, null));
        }

        #endregion

        #region 冲刷 [Flush]

        [Test]
        public void FlushPending_WithBacklog_DrainsImmediately()
        {
            int executed = 0;
            for (int i = 0; i < 8; i++)
            {
                MainThreadDispatcher.Post(() => Interlocked.Increment(ref executed));
            }

            MainThreadDispatcher.FlushPending();

            Assert.AreEqual(8, executed, "冲刷须排空整队列");
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount);
        }

        [Test]
        public void FlushPending_PoisonTask_DoesNotTruncateDrain()
        {
            // 毒任务的 Fatal 经 Debug.LogException（LogType.Exception）
            UtfLogExpect.Exception();
            int afterCount = 0;
            MainThreadDispatcher.Post(() => throw new InvalidOperationException("boom"));
            MainThreadDispatcher.Post(() => afterCount++);

            Assert.DoesNotThrow(() => MainThreadDispatcher.FlushPending());

            Assert.AreEqual(1, afterCount, "毒回调不得截断冲刷");
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount);
        }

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

        [Test]
        public void Send_OnMainThread_ExceptionPropagatesToCaller()
        {
            // 主线程快速路径同步执行，异常直接抛给调用方（语义与 Send 文档一致）
            Assert.Throws<InvalidOperationException>(() =>
                MainThreadDispatcher.Send(() => throw new InvalidOperationException("direct")));
        }

        [Test]
        public void Send_TState_OnMainThread_ExceptionPropagatesToCaller()
        {
            // 状态化 Send 的主线程快速路径与 Send(Action) 同语义：异常直接抛给调用方
            Assert.Throws<InvalidOperationException>(() =>
                MainThreadDispatcher.Send<int>(1, _ => throw new InvalidOperationException("direct")));
        }

        #endregion

        #region 异步结果 [Async Results]

        [Test]
        public void PostAsync_ReturnsResultFromMainQueueExecution()
        {
            UniTask<int> task = MainThreadDispatcher.PostAsync(() => 41 + 1);

            Assert.AreEqual(UniTaskStatus.Pending, task.Status, "Pump 前不应完成");
            MainThreadDispatcher.Pump();

            Assert.AreEqual(UniTaskStatus.Succeeded, task.Status);
            Assert.AreEqual(42, task.GetAwaiter().GetResult());
        }

        [Test]
        public void SendAsync_OnMainThread_CompletesSynchronously()
        {
            UniTask<string> task = MainThreadDispatcher.SendAsync(() => "ok");

            Assert.AreEqual(UniTaskStatus.Succeeded, task.Status, "主线程快速路径应同步完成");
            Assert.AreEqual("ok", task.GetAwaiter().GetResult());
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount, "不应入队");
        }

        [Test]
        public void SendAsync_ExceptionOnMainThread_PropagatesThroughTask()
        {
            UniTask task = MainThreadDispatcher.SendAsync(() => throw new ArithmeticException());

            Assert.AreEqual(UniTaskStatus.Faulted, task.Status);
            Assert.Throws<ArithmeticException>(() => task.GetAwaiter().GetResult());
        }

        [UnityTest]
        public IEnumerator PostAsync_AwaitedWorkStaysOnMainThreadChain() => WaitForTask(async () =>
        {
            var gate = new TaskCompletionSource<bool>(
#if UNITY_2023_1_OR_NEWER
                TaskCreationOptions.RunContinuationsAsynchronously
#endif
            );
            bool resumedOnMain = false;

            UniTask task = MainThreadDispatcher.PostAsync(async () =>
            {
                await gate.Task;
                resumedOnMain = MainThreadDispatcher.IsMainThread;
            });

            MainThreadDispatcher.Pump(); // 启动异步函数，阻塞在 gate
            Assert.AreEqual(UniTaskStatus.Pending, task.Status, "gate 未放行前任务不应完成");

            gate.TrySetResult(true); // 主线程触发续体
            await task;

            Assert.IsTrue(resumedOnMain, "await 续体应驻留主线程（未使用 ConfigureAwait(false)）");
        });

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

        [Test]
        public void Send_TState_OnMainThread_ExecutesImmediatelyWithoutQueueing()
        {
            string received = null;
            MainThreadDispatcher.Send("payload-42", state => received = state);

            Assert.AreEqual("payload-42", received, "主线程快速路径应同步交付状态");
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount, "不应入队");
        }

        [Test]
        public void Send_TState_FromBackgroundThread_FallsBackToQueue()
        {
            int executed = 0;
            int delivered = 0;
            var worker = Task.Run(() => MainThreadDispatcher.Send(42, state => { executed++; delivered = state; }));

            Assert.IsTrue(worker.Wait(2000));
            Assert.AreEqual(0, executed, "后台线程 Send 不应同步执行");
            Assert.AreEqual(1, MainThreadDispatcher.PendingCount);

            MainThreadDispatcher.Pump();
            Assert.AreEqual(1, executed, "泵后应恰好执行一次");
            Assert.AreEqual(42, delivered, "排队路径必须原样交付状态");
        }

        #endregion

        #region 参数校验 [Argument Validation]

        [Test]
        public void Post_NullAction_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => MainThreadDispatcher.Post((Action)null));
        }

        [Test]
        public void Send_NullAction_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => MainThreadDispatcher.Send((Action)null));
        }

        [Test]
        public void Send_TState_NullAction_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => MainThreadDispatcher.Send<int>(1, null));
        }

        [Test]
        public void PostAsync_NullFunc_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => MainThreadDispatcher.PostAsync((Func<int>)null));
        }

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
        public void BeginShutdown_FromBackgroundThread_DropsPendingWithWarning()
        {
            UtfLogExpect.Warning();

            int executed = 0;
            MainThreadDispatcher.Post(() => executed++);

            // 防御路径：非主线程停机无法安全内联执行，丢弃并告警（正常生命周期不经过）
            Task.Run(() => MainThreadDispatcher.BeginShutdown()).Wait(2000);

            Assert.AreEqual(0, executed, "非主线程停机不能内联执行积压任务");
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Warning, "pending action(s) dropped"), "丢弃应告警一次");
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

        [Test]
        public void ResetStatics_RestoresUsableStateAfterShutdown()
        {
            MainThreadDispatcher.BeginShutdown();

            MainThreadDispatcher.ResetStatics();

            int executed = 0;
            MainThreadDispatcher.Post(() => executed++);
            MainThreadDispatcher.Pump();
            Assert.AreEqual(1, executed, "Reset 后应重新接受任务");
        }

        [Test]
        public void Send_CoroutineDuringShutdownWindow_DropsWithWarningInsteadOfNRE()
        {
            UtfLogExpect.Warning();

            // 置位基类退出标记，模拟应用退出窗口（s_ShuttingDown=true → Instance getter 返回 null）
            SingletonMono<MainThreadDispatcher>.s_ShuttingDown = true;

            int started = 0;
            IEnumerator DummyRoutine()
            {
                started++;
                yield break;
            }

            Assert.DoesNotThrow(() => MainThreadDispatcher.Send(DummyRoutine()), "退出窗口的协程 Send 应丢弃并告警，而非 NRE");
            Assert.AreEqual(0, started, "协程不应被启动");
            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Warning, "coroutine dropped"), "丢弃协程应告警一次");
        }

        [Test]
        public void ResetStatics_ClearsStaleQueue()
        {
            int executed = 0;
            MainThreadDispatcher.Post(() => executed++);

            MainThreadDispatcher.ResetStatics();

            Assert.AreEqual(0, MainThreadDispatcher.PendingCount);
            MainThreadDispatcher.Pump();
            Assert.AreEqual(0, executed, "残留任务应随 Reset 一起丢弃");
        }

        #endregion

        #region 可等待操作的停机与取消语义 [Awaitable Shutdown/Cancellation]

        [Test]
        public void PostAsync_Completion_RemovesFromAwaiterRegistry()
        {
            UniTask<int> task = MainThreadDispatcher.PostAsync(() => 1);

            Assert.AreEqual(1, MainThreadDispatcher.PendingAwaiterCount, "挂起期间应在停机注册表中");

            MainThreadDispatcher.Pump();

            Assert.AreEqual(UniTaskStatus.Succeeded, task.Status);
            Assert.AreEqual(0, MainThreadDispatcher.PendingAwaiterCount, "完成后应移出停机注册表");
        }

        [Test]
        public void PostAsync_PendingAtBeginShutdown_TransitionsToCanceled()
        {
            UniTask<int> task = MainThreadDispatcher.PostAsync(() => 1); // 已入队，未 Pump

            Assert.AreEqual(UniTaskStatus.Pending, task.Status);
            Assert.AreEqual(1, MainThreadDispatcher.PendingAwaiterCount);

            MainThreadDispatcher.BeginShutdown();

            Assert.AreEqual(UniTaskStatus.Canceled, task.Status, "停机必须终结挂起的可等待任务，而非永久挂起");
            Assert.AreEqual(0, MainThreadDispatcher.PendingAwaiterCount, "停机后注册表应清空");
            // 经 async lambda 断言会被 Task 基础设施包装为 TaskCanceledException 子类，此处用同步 GetResult 暴露原始异常类型
            Assert.Throws<OperationCanceledException>(() => task.GetAwaiter().GetResult());
        }

        [Test]
        public void PostAsync_AfterShutdown_ReturnsCanceledTaskImmediately()
        {
            MainThreadDispatcher.BeginShutdown();

            UniTask<int> task = MainThreadDispatcher.PostAsync(() => 1);

            Assert.AreEqual(UniTaskStatus.Canceled, task.Status, "停机后的 PostAsync 应立即取消而非入队挂起");
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount, "停机后不应入队");
        }

        [Test]
        public void PostAsync_PreCanceledToken_TaskCanceledWithoutExecution()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            int executed = 0;
            UniTask<int> task = MainThreadDispatcher.PostAsync(() => executed++, cts.Token);

            MainThreadDispatcher.Pump();

            Assert.AreEqual(UniTaskStatus.Canceled, task.Status);
            Assert.AreEqual(0, executed, "已取消的任务在执行前应被跳过");
            Assert.AreEqual(0, MainThreadDispatcher.PendingAwaiterCount);
        }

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

        [Test]
        public void SendAsync_PreCanceledTokenOnMainThread_ReturnsCanceledTaskWithoutExecution()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            int executed = 0;
            UniTask<int> task = MainThreadDispatcher.SendAsync(() => executed++, cts.Token);

            Assert.AreEqual(UniTaskStatus.Canceled, task.Status);
            Assert.AreEqual(0, executed);
            Assert.AreEqual(0, MainThreadDispatcher.PendingCount, "主线程快速路径不应入队");
        }

        [Test]
        public void SendAsync_OnMainThread_OperationCanceledException_MapsToCanceled()
        {
            using var cts = new CancellationTokenSource();

            Action thrower = () => throw new OperationCanceledException(cts.Token);
            UniTask task = MainThreadDispatcher.SendAsync(thrower);

            Assert.AreEqual(UniTaskStatus.Canceled, task.Status, "主线程快速路径的 OCE 应映射为取消，与 PostAsync 语义一致");
            Assert.AreNotEqual(UniTaskStatus.Faulted, task.Status);
        }

        [Test]
        public void PostAsync_ActionThrowsOperationCanceled_MapsToCanceled()
        {
            using var cts = new CancellationTokenSource();

            Action thrower = () => throw new OperationCanceledException(cts.Token);
            UniTask task = MainThreadDispatcher.PostAsync(thrower);

            MainThreadDispatcher.Pump();

            Assert.AreEqual(UniTaskStatus.Canceled, task.Status, "排队路径的 OCE 应映射为取消");
            Assert.AreNotEqual(UniTaskStatus.Faulted, task.Status);
        }

        [Test]
        public void ResetStatics_CancelsPendingAwaiters()
        {
            UniTask<int> task = MainThreadDispatcher.PostAsync(() => 1);
            Assert.AreEqual(1, MainThreadDispatcher.PendingAwaiterCount);

            MainThreadDispatcher.ResetStatics();

            Assert.AreEqual(UniTaskStatus.Canceled, task.Status, "Reset 必须取消挂起的可等待任务（异常退出恢复场景，BeginShutdown 可能未执行）");
            Assert.AreEqual(0, MainThreadDispatcher.PendingAwaiterCount);
        }

        [UnityTest]
        public IEnumerator PostAsync_ShutdownCancellation_CarriesCallerToken() => WaitForTask(async () =>
        {
            using var cts = new CancellationTokenSource();

            UniTask<int> task = MainThreadDispatcher.PostAsync(() => 1, cts.Token);
            MainThreadDispatcher.BeginShutdown();

            try
            {
                await task;
                Assert.Fail("任务应已被停机取消");
            }
            catch (OperationCanceledException oce)
            {
                Assert.AreEqual(cts.Token, oce.CancellationToken, "停机取消应回传调用方令牌以支持异常过滤器匹配");
            }
        });

        /// <summary>
        /// EditMode 无 SynchronizationContext：UniTask/Task 续体落线程池必败（NUnit 报 non-void return value 或主线程违例）。
        /// 统一经 <c>[UnityTest]</c> 协程泵 <c>UniTask.ToCoroutine</c> 执行 async 主体；断言异常原样上抛。
        /// </summary>
        private static IEnumerator WaitForTask(Func<UniTask> body) => UniTask.ToCoroutine(async () => await body());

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

        [Test]
        public void PostAsync_GenericAsyncFunc_SyncThrow_FaultsTask_NeverStaysPending()
        {
            Func<UniTask<int>> syncThrower = () => throw new InvalidOperationException("sync boom");
            UniTask<int> task = MainThreadDispatcher.PostAsync(syncThrower);

            MainThreadDispatcher.Pump();

            Assert.AreEqual(UniTaskStatus.Faulted, task.Status, "同步抛出的异常必须写入完成源，任务不得永久 Pending");
            Assert.Throws<InvalidOperationException>(() => task.GetAwaiter().GetResult());
            Assert.AreEqual(0, MainThreadDispatcher.PendingAwaiterCount, "finally 应清理注册表");
        }

        #endregion

        #region 背压 [Backpressure]

        [Test]
        public void Pump_TimeBudgetDefersRemainingWorkToNextPump()
        {
            int executed = 0;
            const int total = 3;

            for (int i = 0; i < total; i++)
            {
                MainThreadDispatcher.Post(() =>
                {
                    Thread.Sleep(3); // 单任务耗时超出 2ms 预算
                    Interlocked.Increment(ref executed);
                });
            }

            MainThreadDispatcher.Pump(); // 单次泵受预算约束

            Assert.Less(executed, total, "超出时间预算的任务应推迟");
            Assert.GreaterOrEqual(executed, 1, "至少应执行一个任务");

            for (int guard = 0; guard < 20 && MainThreadDispatcher.PendingCount > 0; guard++)
            {
                MainThreadDispatcher.Pump();
            }

            Assert.AreEqual(total, executed, "多次泵后应全部执行完毕");
        }

        [Test]
        public void Post_BacklogExceedsThreshold_WarnsOnlyOnce()
        {
            UtfLogExpect.Warning();

            int threshold = MainThreadDispatcher.BACKLOG_WARN_THRESHOLD;
            // 告警在采样点（每 256 次入队）触发；继续入队验证滞回只告警一次
            for (int i = 0; i < threshold + 512; i++)
            {
                MainThreadDispatcher.Post(() => { });
            }

            Assert.AreEqual(1, CountLogCaptured(ELogLevel.Warning, "backlog exceeds"),
                "背压告警应受滞回约束只出现一次（onMessageLogged 计数，与处理器无关）");
        }

        #endregion
    }
}
