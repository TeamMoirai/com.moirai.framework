using System;
using System.Collections.Generic;
using Moirai.Atropos;
using NUnit.Framework;
using UnityEngine;

namespace Foundation.Utility
{
    /// <summary>
    /// 补间寻址与序列的 EditMode 契约：取值是时间的纯函数，序列句柄托管成员并按序列时间统一求值。
    /// </summary>
    /// <remarks>
    /// 经 dt 注入版 <c>Update(float, float)</c> 与 <c>Seek</c> / <see cref="TweenUtility.Sequence"/> 直接驱动； <br />
    /// 目标用纯 <c>object</c> + <see cref="DefaultTweenEngine.TweenOperationType.CustomFloat"/>，不依赖 Unity 对象。
    /// </remarks>
    [TestFixture]
    public class TweenSeekSequenceTests
    {
        private TweenEngine _originalHandler;

        [SetUp]
        public void SetUp()
        {
            DefaultTweenEngine.TweenTask.ResetStatics();
            // 工程设置装配的可能是插件后端（如 LitMotion），契约允许其不支持序列与寻址；
            // 本套件验证内置引擎本身，显式换入 DefaultTweenEngine，用例结束换回
            _originalHandler = TweenUtility.Handler;
            TweenUtility.Handler = new DefaultTweenEngine();
        }

        [TearDown]
        public void TearDown()
        {
            TweenUtility.Handler = _originalHandler;
            DefaultTweenEngine.TweenTask.ResetStatics();
        }

        #region 寻址 [SEEK]

        [Test]
        public void Seek_Midpoint_MatchesNaturalPlaybackValue()
        {
            var box = new Box();
            long id = CreateFloatTween(box, 0f, 10f, 1f);

            TweenUtility.Seek(id, 0.25f);
            Assert.AreEqual(2.5f, box.Value, 0.0001f, "寻址到 1/4 处写 1/4 值");

            // 对照：另一条同参补间自然播放 0.25s 取同一值（取值是时间的纯函数）
            var twin = new Box();
            long twinId = CreateFloatTween(twin, 0f, 10f, 1f);
            DefaultTweenEngine.TweenTask.Update(0.25f, 0.25f);
            Assert.AreEqual(2.5f, twin.Value, 0.0001f);
            DefaultTweenEngine.TweenTask.Stop(id);
            DefaultTweenEngine.TweenTask.Stop(twinId);
        }

        [Test]
        public void Seek_Backwards_ReturnsToEarlierTimeValue()
        {
            var box = new Box();
            long id = CreateFloatTween(box, 0f, 10f, 1f);

            DefaultTweenEngine.TweenTask.Update(0.8f, 0.8f);
            Assert.AreEqual(8f, box.Value, 0.0001f);

            TweenUtility.Seek(id, 0.2f);
            Assert.AreEqual(2f, box.Value, 0.0001f, "回拨到 0.2s 取该时刻的值");

            DefaultTweenEngine.TweenTask.Update(0.3f, 0.3f);
            Assert.AreEqual(5f, box.Value, 0.0001f, "回拨后从该时刻继续走");
            DefaultTweenEngine.TweenTask.Stop(id);
        }

        [Test]
        public void Seek_ClampsOutOfRangeTimes()
        {
            var box = new Box();
            long id = CreateFloatTween(box, 0f, 10f, 1f);

            TweenUtility.Seek(id, -5f);
            Assert.AreEqual(0f, box.Value, 0.0001f, "越前钳到起点");

            TweenUtility.Seek(id, 99f);
            Assert.AreEqual(10f, box.Value, 0.0001f, "越后钳到终点");
            DefaultTweenEngine.TweenTask.Stop(id);
        }

        [Test]
        public void Seek_ToEnd_WhileRunning_CompletesOnce()
        {
            var box = new Box();
            int completions = 0;
            long id = CreateFloatTween(box, 0f, 10f, 1f, onComplete: () => completions++);

            TweenUtility.Seek(id, 1f);

            Assert.AreEqual(1, completions);
            Assert.AreEqual(10f, box.Value, 0.0001f);
            Assert.IsFalse(TweenUtility.IsAlive(id), "运行中拨到结尾即完成");

            TweenUtility.Seek(id, 0.5f);
            Assert.AreEqual(1, completions, "死句柄上的寻址为 no-op");
        }

        [Test]
        public void Seek_ToEnd_WhilePaused_HoldsEndFrame_AndCompletesOnResume()
        {
            var box = new Box();
            int completions = 0;
            long id = CreateFloatTween(box, 0f, 10f, 1f, onComplete: () => completions++);

            TweenUtility.Pause(id);
            TweenUtility.Seek(id, 1f);

            Assert.AreEqual(0, completions, "暂停中拨到结尾不完成");
            Assert.AreEqual(10f, box.Value, 0.0001f, "停在终帧");
            Assert.IsTrue(TweenUtility.IsAlive(id), "暂停中拨到结尾保持存活");

            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);
            Assert.AreEqual(0, completions, "暂停中不完成");
            Assert.AreEqual(10f, box.Value, 0.0001f);

            TweenUtility.Resume(id);
            DefaultTweenEngine.TweenTask.Update(0.01f, 0.01f);
            Assert.AreEqual(1, completions, "恢复后下一帧完成");
            Assert.IsFalse(TweenUtility.IsAlive(id));
        }

        [Test]
        public void Seek_IntoStartDelay_WritesNothing()
        {
            var box = new Box();
            long id = CreateFloatTween(box, 0f, 10f, 1f, startDelay: 1f);

            TweenUtility.Seek(id, 0.5f);
            Assert.AreEqual(0f, box.Value, "拨进延迟期钉在起点值");
            Assert.IsTrue(TweenUtility.IsAlive(id));
            DefaultTweenEngine.TweenTask.Stop(id);
        }

        [Test]
        public void Seek_Cycles_ScrubsAcrossCycleBoundary()
        {
            var box = new Box();
            long id = CreateFloatTween(box, 0f, 10f, 1f, cycles: 2, cycleMode: TweenUtility.ECycleMode.Restart);

            TweenUtility.Seek(id, 1.25f);
            Assert.AreEqual(2.5f, box.Value, 0.0001f, "寻址跨循环边界：第 2 循环 1/4 处");
            DefaultTweenEngine.TweenTask.Stop(id);
        }

        [Test]
        public void GetTotalDuration_SumsDelayAndAllCycles()
        {
            long id = CreateFloatTween(new Box(), 0f, 10f, 1f, cycles: 3, startDelay: 0.5f);
            Assert.AreEqual(3.5f, TweenUtility.GetTotalDuration(id), 0.0001f);

            TweenUtility.Stop(id);
            Assert.AreEqual(0f, TweenUtility.GetTotalDuration(id), "死句柄时长为 0");
        }

        [Test]
        public void Seek_DeadId_IsNoOp()
        {
            long id = CreateFloatTween(new Box(), 0f, 10f, 1f);
            TweenUtility.Complete(id);

            Assert.DoesNotThrow(() => TweenUtility.Seek(id, 0.5f));
        }

        #endregion

        #region 序列 [SEQUENCE]

        [Test]
        public void Sequence_Append_PlaysMembersBackToBack()
        {
            var first = new Box();
            var second = new Box();
            long a = CreateFloatTween(first, 0f, 10f, 1f);
            long b = CreateFloatTween(second, 0f, 10f, 1f);

            long sequenceId = TweenUtility.Sequence()
                .Append(a)
                .Append(b)
                .Run();

            Assert.AreEqual(2f, TweenUtility.GetTotalDuration(sequenceId), 0.0001f, "序列时长 = 各成员时长之和");

            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);
            Assert.AreEqual(5f, first.Value, 0.0001f, "前半段播放第一个成员");
            Assert.AreEqual(0f, second.Value, "未开始的成员钉在起点值");

            DefaultTweenEngine.TweenTask.Update(0.75f, 0.75f);
            Assert.AreEqual(10f, first.Value, 0.0001f, "第一个成员走完停在终值");
            Assert.AreEqual(2.5f, second.Value, 0.0001f, "后半段播放第二个成员");

            DefaultTweenEngine.TweenTask.Update(0.9f, 0.9f);
            Assert.IsFalse(TweenUtility.IsAlive(sequenceId), "序列自然完成");
            Assert.IsFalse(TweenUtility.IsAlive(a), "成员随序列一并回收");
            Assert.IsFalse(TweenUtility.IsAlive(b));
            Assert.AreEqual(10f, second.Value, 0.0001f);
        }

        [Test]
        public void Sequence_Join_PlaysMembersInParallel()
        {
            var first = new Box();
            var second = new Box();
            long a = CreateFloatTween(first, 0f, 10f, 1f);
            long b = CreateFloatTween(second, 0f, 20f, 1f);

            long sequenceId = TweenUtility.Sequence()
                .Append(a)
                .Join(b)
                .Run();

            Assert.AreEqual(1f, TweenUtility.GetTotalDuration(sequenceId), 0.0001f, "并行成员不叠加时长");

            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);
            Assert.AreEqual(5f, first.Value, 0.0001f);
            Assert.AreEqual(10f, second.Value, 0.0001f, "并行成员按同一序列时间各自推进");
            DefaultTweenEngine.TweenTask.Stop(sequenceId);
        }

        [Test]
        public void Sequence_Insert_AndInterval_PositionMembersOnTimeline()
        {
            var first = new Box();
            var second = new Box();
            long a = CreateFloatTween(first, 0f, 10f, 1f);
            long b = CreateFloatTween(second, 0f, 10f, 1f);

            long sequenceId = TweenUtility.Sequence()
                .Append(a)
                .AppendInterval(1f)
                .Insert(1.5f, b)
                .Run();

            Assert.AreEqual(2.5f, TweenUtility.GetTotalDuration(sequenceId), 0.0001f);

            DefaultTweenEngine.TweenTask.Update(1.2f, 1.2f);
            Assert.AreEqual(10f, first.Value, 0.0001f, "第一个成员已走完");
            Assert.AreEqual(0f, second.Value, "空等期内第二个成员钉在起点值");

            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);
            Assert.AreEqual(2f, second.Value, 0.0001f, "第二个成员从 1.5s 起播（此时本地时间 0.2s）");
            DefaultTweenEngine.TweenTask.Stop(sequenceId);
        }

        [Test]
        public void Sequence_Completion_FiresMemberAndSequenceCallbacks()
        {
            var box = new Box();
            var memberCallbacks = new List<long>();
            int sequenceCompletions = 0;
            long a = 0;
            long b = 0;
            a = CreateFloatTween(box, 0f, 10f, 1f, onComplete: () => memberCallbacks.Add(a));
            b = CreateFloatTween(box, 0f, 10f, 1f, onComplete: () => memberCallbacks.Add(b));

            long sequenceId = TweenUtility.Sequence()
                .Append(a)
                .Append(b)
                .Run(cycles: 1, onComplete: () => sequenceCompletions++);

            DefaultTweenEngine.TweenTask.Update(3f, 3f);

            Assert.AreEqual(1, sequenceCompletions, "序列 OnComplete 恰好一次");
            Assert.AreEqual(2, memberCallbacks.Count, "两个成员的 OnComplete 各触发一次");
            Assert.IsFalse(TweenUtility.IsAlive(sequenceId));
            Assert.IsFalse(TweenUtility.IsAlive(a));
            Assert.IsFalse(TweenUtility.IsAlive(b));
        }

        [Test]
        public void Sequence_Stop_StopsMembers_WithoutMemberCallbacks()
        {
            var first = new Box();
            var second = new Box();
            int memberCallbacks = 0;
            long a = CreateFloatTween(first, 0f, 10f, 1f, onComplete: () => memberCallbacks++);
            long b = CreateFloatTween(second, 0f, 10f, 1f, onComplete: () => memberCallbacks++);

            long sequenceId = TweenUtility.Sequence().Append(a).Append(b).Run();
            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);

            TweenUtility.Stop(sequenceId);

            Assert.IsFalse(TweenUtility.IsAlive(sequenceId));
            Assert.IsFalse(TweenUtility.IsAlive(a), "成员随序列停止一并回收");
            Assert.IsFalse(TweenUtility.IsAlive(b));
            Assert.AreEqual(0, memberCallbacks, "停止不触发成员回调");
            Assert.AreEqual(5f, first.Value, 0.0001f, "停在当前值");
        }

        [Test]
        public void Sequence_CyclesRestart_ReplaysMembers()
        {
            var box = new Box();
            long a = CreateFloatTween(box, 0f, 10f, 1f);

            long sequenceId = TweenUtility.Sequence().Append(a).Run(cycles: 2);

            DefaultTweenEngine.TweenTask.Update(1.5f, 1.5f);
            Assert.AreEqual(5f, box.Value, 0.0001f, "第 2 循环半程重放同一轨迹");

            DefaultTweenEngine.TweenTask.Update(1f, 1f);
            Assert.IsFalse(TweenUtility.IsAlive(sequenceId));
            Assert.AreEqual(10f, box.Value, 0.0001f, "完成后停在终值");
        }

        [Test]
        public void Sequence_Seek_ScrubsMembersToSequenceTime()
        {
            var first = new Box();
            var second = new Box();
            long a = CreateFloatTween(first, 0f, 10f, 1f);
            long b = CreateFloatTween(second, 0f, 10f, 1f);

            long sequenceId = TweenUtility.Sequence().Append(a).Append(b).Run();

            TweenUtility.Seek(sequenceId, 1.5f);
            Assert.AreEqual(10f, first.Value, 0.0001f, "第一个成员落在终帧");
            Assert.AreEqual(5f, second.Value, 0.0001f, "第二个成员落在本地 0.5s");

            TweenUtility.Seek(sequenceId, 0.25f);
            Assert.AreEqual(2.5f, first.Value, 0.0001f, "回拨后第一个成员回到 0.25s");
            Assert.AreEqual(0f, second.Value, "回拨后第二个成员退回起点值");

            DefaultTweenEngine.TweenTask.Stop(sequenceId);
        }

        [Test]
        public void Sequence_Seek_ToEnd_CompletesSequenceAndMembers()
        {
            var box = new Box();
            int sequenceCompletions = 0;
            long a = CreateFloatTween(box, 0f, 10f, 1f);
            long b = CreateFloatTween(box, 0f, 10f, 1f, onComplete: () => { });

            long sequenceId = TweenUtility.Sequence().Append(a).Append(b)
                .Run(onComplete: () => sequenceCompletions++);

            TweenUtility.Seek(sequenceId, 99f);

            Assert.AreEqual(1, sequenceCompletions);
            Assert.IsFalse(TweenUtility.IsAlive(sequenceId));
            Assert.IsFalse(TweenUtility.IsAlive(a));
            Assert.IsFalse(TweenUtility.IsAlive(b));
            Assert.AreEqual(10f, box.Value, 0.0001f);
        }

        [Test]
        public void Sequence_Pause_FreezesMembers()
        {
            var box = new Box();
            long a = CreateFloatTween(box, 0f, 10f, 1f);

            long sequenceId = TweenUtility.Sequence().Append(a).Run();
            TweenUtility.Pause(sequenceId);

            DefaultTweenEngine.TweenTask.Update(1f, 1f);
            Assert.AreEqual(-1f, box.Value, "暂停的序列不推进成员");

            TweenUtility.Resume(sequenceId);
            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);
            Assert.AreEqual(5f, box.Value, 0.0001f, "恢复后照常推进");
            TweenUtility.Stop(sequenceId);
        }

        [Test]
        public void Sequence_MemberCompleteFiresPerPass_WhenScrubbedBackAndForth()
        {
            var first = new Box();
            var second = new Box();
            int memberCompletions = 0;
            long a = CreateFloatTween(first, 0f, 10f, 1f, onComplete: () => memberCompletions++);
            long b = CreateFloatTween(second, 0f, 10f, 1f);

            long sequenceId = TweenUtility.Sequence().Append(a).Append(b).Run();

            TweenUtility.Seek(sequenceId, 1.25f);
            Assert.AreEqual(1, memberCompletions, "第一个成员被拨过终点触发一次");

            TweenUtility.Seek(sequenceId, 0.5f);
            TweenUtility.Seek(sequenceId, 1.25f);
            Assert.AreEqual(2, memberCompletions, "回拨清零后再次越过终点再触发一次");

            TweenUtility.Seek(sequenceId, 0.5f);
            TweenUtility.Seek(sequenceId, 0.25f);
            Assert.AreEqual(2, memberCompletions, "回拨不收回已触发的回调");
            TweenUtility.Stop(sequenceId);
        }

        [Test]
        public void Sequence_RejectsDead_DuplicateOrNestedMembers()
        {
            var box = new Box();
            long a = CreateFloatTween(box, 0f, 10f, 1f);

            long sequenceId = TweenUtility.Sequence().Append(a).Run();

            // 成员已被上一个序列接管
            GameException taken = Assert.Throws<GameException>(() =>
                TweenUtility.Sequence().Append(a).Run());
            StringAssert.Contains("sequence", taken.Message);

            TweenUtility.Stop(sequenceId);

            GameException dead = Assert.Throws<GameException>(() =>
                TweenUtility.Sequence().Append(a).Run());
            StringAssert.Contains("alive", dead.Message);

            // 嵌套：成员序列不能被编入另一序列
            long inner = TweenUtility.Sequence().Append(CreateFloatTween(box, 0f, 1f, 1f)).Run();
            GameException nested = Assert.Throws<GameException>(() =>
                TweenUtility.Sequence().Append(inner).Run());
            StringAssert.Contains("nested", nested.Message);
            DefaultTweenEngine.TweenTask.StopAll(null);
        }

        [Test]
        public void Sequence_RejectsMismatchedLengths_AndNegativeOffset()
        {
            long a = CreateFloatTween(new Box(), 0f, 10f, 1f);

            Assert.Throws<GameException>(() => DefaultTweenEngine.TweenTask.CreateSequence(
                new long[] { a, a }, new float[] { 0f }, 0f, 1, TweenUtility.ECycleMode.Restart, default, false, null));
            Assert.Throws<GameException>(() => DefaultTweenEngine.TweenTask.CreateSequence(
                new long[] { a }, new float[] { -1f }, 0f, 1, TweenUtility.ECycleMode.Restart, default, false, null));
            Assert.Throws<GameException>(() => DefaultTweenEngine.TweenTask.CreateSequence(
                Array.Empty<long>(), Array.Empty<float>(), 0f, 1, TweenUtility.ECycleMode.Restart, default, false, null));
            Assert.Throws<GameException>(() => DefaultTweenEngine.TweenTask.CreateSequence(
                new long[] { a }, new float[] { 0f }, 0f, 1, TweenUtility.ECycleMode.Incremental, default, false, null));
            DefaultTweenEngine.TweenTask.Stop(a);
        }

        #endregion

        #region 构建助手 [BUILD HELPERS]

        private sealed class Box
        {
            public float Value = -1f;
        }

        private static long CreateFloatTween(object target, float start, float end, float duration,
            int cycles = 1, TweenUtility.ECycleMode cycleMode = TweenUtility.ECycleMode.Restart,
            float startDelay = 0f, Action onComplete = null)
        {
            var state = new DefaultTweenEngine.TweenState
            {
                Target = target,
                OperationType = DefaultTweenEngine.TweenOperationType.CustomFloat,
                Duration = duration,
                StartX = start,
                EndX = end,
                Cycles = cycles,
                CycleMode = cycleMode,
                HasDelay = startDelay > 0f,
                StartDelay = startDelay,
                OnUpdateObjectFloat = (t, v) => ((Box)t).Value = v,
                OnComplete = onComplete,
            };
            return DefaultTweenEngine.TweenTask.Create(in state);
        }

        #endregion
    }
}
