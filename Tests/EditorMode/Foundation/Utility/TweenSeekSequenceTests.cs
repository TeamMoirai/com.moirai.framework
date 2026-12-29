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
        public void Seek_Cycles_ScrubsAcrossCycleBoundary()
        {
            var box = new Box();
            long id = CreateFloatTween(box, 0f, 10f, 1f, cycles: 2, cycleMode: TweenUtility.ECycleMode.Restart);

            TweenUtility.Seek(id, 1.25f);
            Assert.AreEqual(2.5f, box.Value, 0.0001f, "寻址跨循环边界：第 2 循环 1/4 处");
            DefaultTweenEngine.TweenTask.Stop(id);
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
