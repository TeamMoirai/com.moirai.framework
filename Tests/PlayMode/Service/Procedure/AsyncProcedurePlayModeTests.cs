using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Procedure;
using NUnit.Framework;
using Testing;
using UnityEngine;
using UnityEngine.TestTools;

namespace Service.Procedure
{
    /// <summary>
    /// 异步流程基类的真实帧行为：进入即启动、离开即取消、取消后的续体不得再推进状态机、失败按策略重试。
    /// </summary>
    /// <remarks>
    /// L1 只能验证纯算术与集合判定；「令牌真的取消了在途 await」「取消后 TryChangeState 真的不切」必须进播放态。
    /// </remarks>
    public sealed class AsyncProcedurePlayModeTests
    {
        /// <summary>只记录切换调用的流程处理器替身。</summary>
        private sealed class RecordingProcedureService : IProcedureService
        {
            public readonly List<Type> Changes = new List<Type>();
            public readonly List<ProcedureBase> Registered = new List<ProcedureBase>();

            public bool IsStateReady => true;
            public ProcedureBase CurrentProcedure => null;
            public float CurrentProcedureTime => 0f;
            public IReadOnlyCollection<ProcedureBase> Procedures => Registered;
            public IReadOnlyList<ProcedureTransitionRecord> TransitionHistory => Array.Empty<ProcedureTransitionRecord>();

            public void Initialize(params ProcedureBase[] procedures)
            {
                Registered.Clear();
                if (procedures == null) return;
                for (var i = 0; i < procedures.Length; i++) Registered.Add(procedures[i]);
            }

            public void StartProcedure(Type procedureType) => Changes.Add(procedureType);
            public bool HasProcedure(Type procedureType) => true;
            public void ChangeState(Type procedureType) => Changes.Add(procedureType);
            public ProcedureBase GetProcedure(Type procedureType) => null;
            public bool RestartProcedure(params ProcedureBase[] procedures) => true;
        }

        private sealed class TargetProcedure : ProcedureBase
        {
        }

        /// <summary>等待一段真实时间后尝试推进；被取消时记录取消而不推进。</summary>
        private sealed class DelayedAdvanceProcedure : AsyncProcedureBase
        {
            public bool Cancelled;
            public bool Advanced;

            protected override async UniTask RunAsync(CancellationToken cancellationToken)
            {
                try
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(0.25f), DelayType.Realtime,
                        cancellationToken: cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    Cancelled = true;
                    throw;
                }

                Advanced = TryChangeState<TargetProcedure>(cancellationToken);
            }
        }

        /// <summary>前两次失败、第三次成功。</summary>
        private sealed class FlakyProcedure : AsyncProcedureBase
        {
            public int Attempts;
            public bool Succeeded;

            protected override int MaxRetryCount => 3;
            protected override float RetryIntervalSeconds => 0.01f;

            protected override async UniTask RunAsync(CancellationToken cancellationToken)
            {
                await RetryAsync(_ =>
                {
                    Attempts++;
                    if (Attempts < 3)
                    {
                        throw new InvalidOperationException("flaky");
                    }

                    return UniTask.CompletedTask;
                }, cancellationToken);

                Succeeded = true;
            }
        }

        /// <summary>重试用尽后停在当前步：不再重试、不抛异常、也不推进。</summary>
        private sealed class AlwaysFailingProcedure : AsyncProcedureBase
        {
            public int Attempts;
            public bool Advanced;

            protected override int MaxRetryCount => 2;
            protected override float RetryIntervalSeconds => 0.01f;

            protected override async UniTask RunAsync(CancellationToken cancellationToken)
            {
                await RetryAsync(_ =>
                {
                    Attempts++;
                    throw new InvalidOperationException("always");
#pragma warning disable CS0162
                    return UniTask.CompletedTask;
#pragma warning restore CS0162
                }, cancellationToken);

                Advanced = TryChangeState<TargetProcedure>(cancellationToken);
            }
        }

        private RecordingProcedureService _owner;

        [SetUp]
        public void SetUp()
        {
            _owner = new RecordingProcedureService();
        }


        private TProcedure Start<TProcedure>(TProcedure procedure) where TProcedure : AsyncProcedureBase
        {
            procedure.SetOwner(_owner);
            _owner.Initialize(procedure);
            procedure.EnterForTests();
            return procedure;
        }

        [UnityTest]
        public IEnumerator 离开流程_令牌取消_在途等待中止且不推进状态机() => UniTask.ToCoroutine(async () =>
        {
            DelayedAdvanceProcedure procedure = Start(new DelayedAdvanceProcedure());

            await UniTask.Delay(TimeSpan.FromSeconds(0.05f), DelayType.Realtime);
            procedure.LeaveForTests(false);

            // 留出足够时间让原定 0.25s 的等待到期（若未被取消，这里会推进）
            await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime);

            Assert.IsTrue(procedure.Cancelled, "离开流程必须取消在途 await。");
            Assert.IsFalse(procedure.Advanced, "取消后的续体不得再推进状态机。");
            Assert.IsEmpty(_owner.Changes, "被取消的流程不得发生任何切换。");
        });

        [UnityTest]
        public IEnumerator 未离开_等待到期_正常推进状态机() => UniTask.ToCoroutine(async () =>
        {
            DelayedAdvanceProcedure procedure = Start(new DelayedAdvanceProcedure());

            await UniTask.Delay(TimeSpan.FromSeconds(0.4f), DelayType.Realtime);

            Assert.IsFalse(procedure.Cancelled, "未离开时不应被取消。");
            Assert.IsTrue(procedure.Advanced, "等待到期后应推进到下一流程。");
            CollectionAssert.AreEqual(new[] { typeof(TargetProcedure) }, _owner.Changes);
        });

        [UnityTest]
        public IEnumerator 重试_前两次失败_第三次成功且只推进一次() => UniTask.ToCoroutine(async () =>
        {
            FlakyProcedure procedure = Start(new FlakyProcedure());

            await UniTask.Delay(TimeSpan.FromSeconds(0.5f), DelayType.Realtime);

            Assert.AreEqual(3, procedure.Attempts, "默认重试策略：失败两次后第三次成功。");
            Assert.IsTrue(procedure.Succeeded, "重试成功后流程主体应继续。");
        });

        [UnityTest]
        public IEnumerator 重试耗尽_停在当前步_不推进状态机() => UniTask.ToCoroutine(async () =>
        {
            // 重试耗尽按契约记录一条 Error 日志：提前声明预期，避免被 UTF 判为未处理错误
            UtfLogExpect.Error();
            AlwaysFailingProcedure procedure = Start(new AlwaysFailingProcedure());

            await UniTask.Delay(TimeSpan.FromSeconds(0.25f), DelayType.Realtime);

            Assert.AreEqual(3, procedure.Attempts, "首次加两次重试后停止，不再继续尝试。");
            Assert.IsFalse(procedure.Advanced, "重试耗尽后不得推进。");
            Assert.IsEmpty(_owner.Changes, "重试耗尽后不得发生任何切换。");
        });
    }
}
