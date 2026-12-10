using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine.TestTools;
using static Moirai.Atropos.LogSink;
using System.Threading;

namespace Kernel
{
    /// <summary>
    /// 关闭预算用例：单项超时记 Fatal 并进入同步兜底、作用域预算耗尽后余下服务不再等待、预算内完成不记 Fatal。
    /// </summary>
    public class ShutdownBudgetTests
    {
        private List<(ELogLevel Level, string Message)> _capturedLogs;

        [SetUp]
        public void SetUp()
        {
            _capturedLogs = new List<(ELogLevel, string)>();
            LogUtility.onMessageLogged += CaptureLog;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= CaptureLog;
            GameAppSettings.s_ShutdownTimeoutForTests = null;
            GameAppSettings.s_ServiceShutdownTimeoutForTests = null;
        }

        private void CaptureLog(ELogLevel level, string message, Exception exception)
        {
            _capturedLogs.Add((level, message));
        }

        private int CountFatalBudgetLogs()
        {
            return _capturedLogs.FindAll(l => l.Level == ELogLevel.Fatal && l.Message.Contains("budget")).Count;
        }

        [UnityTest]
        public IEnumerator DisposeAsync_ServiceExceedsPerServiceBudget_LogsFatalAndRunsSyncShutdown() => AsyncTestSupport.WaitForTask(async () =>
        {
            UtfLogExpect.Error();
            var world = new ServiceWorld
            {
                ShutdownBudget = new ShutdownBudget(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(50)),
            };
            var stuck = new StuckShutdownService();
            world.Register(EServiceScopeKind.App, stuck);
            world.Initialize();

            var stopwatch = Stopwatch.StartNew();
            await world.DisposeAsync();

            Assert.IsTrue(stuck.AsyncShutdownRan, "异步关闭阶段必须被调用（令牌取消等同步段由此发生）");
            Assert.IsTrue(stuck.SyncShutdownRan, "超时后仍须执行同步 OnShutdown 兜底");
            Assert.Less(stopwatch.ElapsedMilliseconds, 3000, "单项预算耗尽后不得继续等待");
            Assert.AreEqual(1, CountFatalBudgetLogs(), "单项超时应记一次 Fatal");
        });

        [UnityTest]
        public IEnumerator DisposeAsync_ScopeBudgetExhausted_RemainingServicesNotAwaited() => AsyncTestSupport.WaitForTask(async () =>
        {
            UtfLogExpect.Error();
            UtfLogExpect.Error();
            var world = new ServiceWorld
            {
                ShutdownBudget = new ShutdownBudget(TimeSpan.FromMilliseconds(80), TimeSpan.FromSeconds(5)),
            };
            var first = new StuckShutdownServiceA();
            var second = new StuckShutdownServiceB();
            world.Register(EServiceScopeKind.App, first);
            world.Register(EServiceScopeKind.App, second);
            world.Initialize();

            var stopwatch = Stopwatch.StartNew();
            await world.DisposeAsync();

            Assert.IsTrue(first.SyncShutdownRan && second.SyncShutdownRan, "两个服务都必须走完同步兜底");
            Assert.IsTrue(second.AsyncShutdownRan, "作用域预算耗尽时仍须调用 OnShutdownAsync（放弃等待而非跳过调用）");
            Assert.Less(stopwatch.ElapsedMilliseconds, 3000, "作用域预算耗尽后不得按单项预算继续等待");
            Assert.AreEqual(2, CountFatalBudgetLogs(), "两个超时各记一次 Fatal");
        });

        [UnityTest]
        public IEnumerator DisposeAsync_ServiceCompletesWithinBudget_NoFatal() => AsyncTestSupport.WaitForTask(async () =>
        {
            var world = new ServiceWorld { ShutdownBudget = ShutdownBudget.Default };
            var fast = new FastShutdownService();
            world.Register(EServiceScopeKind.App, fast);
            world.Initialize();

            await world.DisposeAsync();

            Assert.IsTrue(fast.AsyncShutdownRan && fast.SyncShutdownRan);
            Assert.AreEqual(0, CountFatalBudgetLogs(), "预算内完成不得记 Fatal");
        });

        [Test]
        public void GameAppSettings_DefaultBudget_MatchesPlan()
        {
            var budget = GameAppSettings.ShutdownBudget;

            Assert.AreEqual(TimeSpan.FromSeconds(5), budget.ScopeTotal, "作用域总计预算初值 5 秒");
            Assert.AreEqual(TimeSpan.FromSeconds(2), budget.PerService, "单服务预算初值 2 秒");
        }

        [UnityTest]
        public IEnumerator GameServices_ShutdownAsync_AppliesConfiguredBudget() => AsyncTestSupport.WaitForTask(async () =>
        {
            UtfLogExpect.Error();
            GameAppSettings.s_ShutdownTimeoutForTests = TimeSpan.FromSeconds(5);
            GameAppSettings.s_ServiceShutdownTimeoutForTests = TimeSpan.FromMilliseconds(50);
            GameServices.Shutdown();

            var stuck = new StuckShutdownService();
            GameServices.RegisterService(EServiceScopeKind.App, typeof(StuckShutdownService), stuck);
            await GameServices.Default.InitializeAsync();

            var stopwatch = Stopwatch.StartNew();
            await GameServices.ShutdownAsync();

            Assert.IsTrue(stuck.SyncShutdownRan, "默认世界的关闭同样必须走完同步兜底");
            Assert.Less(stopwatch.ElapsedMilliseconds, 3000, "默认世界应按 GameAppSettings 的预算等待，而非无限等待");
            Assert.AreEqual(1, CountFatalBudgetLogs());
        });

        [UnityTest]
        public IEnumerator DisposeAsync_PerServiceBudgetExpires_CancelsBudgetToken() => AsyncTestSupport.WaitForTask(async () =>
        {
            UtfLogExpect.Error();
            var world = new ServiceWorld
            {
                ShutdownBudget = new ShutdownBudget(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(50)),
            };
            var probe = new BudgetTokenProbeService();
            world.Register(EServiceScopeKind.App, probe);
            world.Initialize();

            await world.DisposeAsync();

            Assert.IsTrue(probe.TokenObserved, "OnShutdownAsync 必须收到预算令牌");
            Assert.IsTrue(probe.TokenCancelled, "预算耗尽后令牌必须取消，让在途 await 协作退出而非只能被放弃等待");
            Assert.IsTrue(probe.SyncShutdownRan, "令牌取消后仍须执行同步 OnShutdown 兜底");
        });

        /// <summary>
        /// 永不完成异步关闭的探针服务（无 <c>[Serializable]</c>，避免进 ProviderDropdown 候选）。
        /// </summary>
        private abstract class StuckShutdownServiceBase : ServiceBase, IAsyncShutdownService
        {
            public bool AsyncShutdownRan { get; private set; }
            public bool SyncShutdownRan { get; private set; }

            public UniTask OnShutdownAsync(CancellationToken cancellationToken)
            {
                AsyncShutdownRan = true;
                return UniTask.Never(default);
            }

            protected override void OnShutdown()
            {
                SyncShutdownRan = true;
            }
        }

        /// <summary>
        /// 探针 A：独立类型避免同契约二次注册被重复契约策略丢弃。
        /// </summary>
        private sealed class StuckShutdownServiceA : StuckShutdownServiceBase
        {
        }

        /// <summary>
        /// 探针 B：独立类型避免同契约二次注册被重复契约策略丢弃。
        /// </summary>
        private sealed class StuckShutdownServiceB : StuckShutdownServiceBase
        {
        }

        /// <summary>
        /// 永不完成异步关闭的探针（单一实例场景用）。
        /// </summary>
        private sealed class StuckShutdownService : StuckShutdownServiceBase
        {
        }

        /// <summary>
        /// 一帧内完成异步关闭的探针服务。
        /// </summary>
        private sealed class FastShutdownService : ServiceBase, IAsyncShutdownService
        {
            public bool AsyncShutdownRan { get; private set; }
            public bool SyncShutdownRan { get; private set; }

            public async UniTask OnShutdownAsync(CancellationToken cancellationToken)
            {
                AsyncShutdownRan = true;
                await UniTask.Yield();
            }

            protected override void OnShutdown()
            {
                SyncShutdownRan = true;
            }
        }

        /// <summary>
        /// 预算令牌探针：异步关闭等到令牌取消才返回，用于验证预算耗尽确实取消令牌。
        /// </summary>
        private sealed class BudgetTokenProbeService : ServiceBase, IAsyncShutdownService
        {
            public bool TokenObserved { get; private set; }
            public bool TokenCancelled { get; private set; }
            public bool SyncShutdownRan { get; private set; }

            public UniTask OnShutdownAsync(CancellationToken cancellationToken)
            {
                TokenObserved = true;
                return AwaitCancellationAsync(cancellationToken);
            }

            private async UniTask AwaitCancellationAsync(CancellationToken cancellationToken)
            {
                try
                {
                    await UniTask.Never(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    TokenCancelled = true;
                }
            }

            protected override void OnShutdown()
            {
                SyncShutdownRan = true;
            }
        }
    }
}
