using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using static Moirai.Atropos.LogSink;

namespace Foundation.Utility
{
    /// <summary>
    /// <see cref="DefaultTweenEngine.TweenTask"/> 静态核心的 EditMode 单元测试。
    /// </summary>
    /// <remarks>
    /// 经 dt 注入版 <c>Update(float, float)</c> 直接驱动，不依赖引擎时间与帧监听；覆盖 ID 版本防别名、槽位回收复用、完成/停止语义、重入安全、 <br />
    /// 循环模式（Restart/Yoyo/Incremental/Rewind）、延迟、销毁目标与参数校验。 <br />
    /// 销毁警告的内容断言经 <see cref="LogUtility.onMessageLogged"/> 捕获（与处理器无关）；UTF 消噪经 <c>UtfLogExpect</c> 统一声明。
    /// </remarks>
    [TestFixture]
    public class TweenTaskTests
    {
        private GameObject _go;
        private Transform _transform;
        private List<(ELogLevel Level, string Message)> _logs;
        private Action<ELogLevel, string, Exception> _logCallback;

        [SetUp]
        public void SetUp()
        {
            DefaultTweenEngine.TweenTask.ResetStatics();
            _go = new GameObject("TweenTaskTests");
            _transform = _go.transform;
            _transform.position = Vector3.zero;

            _logs = new List<(ELogLevel, string)>();
            _logCallback = (level, message, _) => _logs.Add((level, message));
            LogUtility.onMessageLogged += _logCallback;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= _logCallback;
            DefaultTweenEngine.TweenTask.ResetStatics();
            UnityEngine.Object.DestroyImmediate(_go);
        }



        #region 创建与 ID [CREATE & ID]

        [Test]
        public void Create_ReturnsNonZeroId_And_IsAlive()
        {
            long id = CreatePositionTween(Vector3.zero, Vector3.one, 1f);

            Assert.AreNotEqual(0L, id);
            Assert.IsTrue(DefaultTweenEngine.TweenTask.IsAlive(id));
        }


        [Test]
        public void StopAll_ClearsTargetTweens_Selectively()
        {
            var go2 = new GameObject("other");
            long id1 = CreatePositionTween(Vector3.zero, Vector3.one, 1f);
            long id2 = CreatePositionTweenOn(go2.transform, Vector3.zero, Vector3.one, 1f);

            int stopped = DefaultTweenEngine.TweenTask.StopAll(_transform);

            Assert.AreEqual(1, stopped);
            Assert.IsFalse(DefaultTweenEngine.TweenTask.IsAlive(id1));
            Assert.IsTrue(DefaultTweenEngine.TweenTask.IsAlive(id2));

            DefaultTweenEngine.TweenTask.StopAll(null);
            Assert.IsFalse(DefaultTweenEngine.TweenTask.IsAlive(id2));
            UnityEngine.Object.DestroyImmediate(go2);
        }


        #endregion

        #region 完成语义 [COMPLETION SEMANTICS]

        [Test]
        public void NaturalCompletion_AppliesEndValue_And_FiresCallbackOnce()
        {
            int callbacks = 0;
            long id = CreatePositionTween(Vector3.zero, new Vector3(10f, 0f, 0f), 1f,
                onComplete: () => callbacks++);

            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);
            Assert.AreEqual(0, callbacks, "半程不应回调");
            Assert.AreEqual(5f, _transform.position.x, 0.0001f, "Linear 半程值");

            DefaultTweenEngine.TweenTask.Update(0.6f, 0.6f);
            Assert.AreEqual(1, callbacks, "超程后恰好回调一次");
            Assert.AreEqual(10f, _transform.position.x, 0.0001f, "完成时落在终值");
            Assert.IsFalse(DefaultTweenEngine.TweenTask.IsAlive(id));
        }


        [Test]
        public void Stop_KillsWithoutCallback()
        {
            int callbacks = 0;
            long id = CreatePositionTween(Vector3.zero, new Vector3(10f, 0f, 0f), 1f,
                onComplete: () => callbacks++);

            DefaultTweenEngine.TweenTask.Update(0.25f, 0.25f);
            DefaultTweenEngine.TweenTask.Stop(id);

            Assert.AreEqual(0, callbacks, "Stop = 中断，不触发 OnComplete");
            Assert.IsFalse(DefaultTweenEngine.TweenTask.IsAlive(id));
            Assert.AreEqual(2.5f, _transform.position.x, 0.0001f, "Stop 停在当前值（2.5），不应用终值");
        }


        [Test]
        public void OnComplete_Exception_DoesNotBreakUpdateLoop()
        {
            UtfLogExpect.Error();
            long badId = CreatePositionTween(Vector3.zero, new Vector3(5f, 0f, 0f), 1f,
                onComplete: () => throw new InvalidOperationException("boom"));
            int good = 0;
            long goodId = CreatePositionTween(Vector3.zero, new Vector3(7f, 0f, 0f), 1f,
                onComplete: () => good++);

            DefaultTweenEngine.TweenTask.Update(2f, 2f);

            Assert.IsFalse(DefaultTweenEngine.TweenTask.IsAlive(badId));
            Assert.IsFalse(DefaultTweenEngine.TweenTask.IsAlive(goodId));
            Assert.AreEqual(1, good, "异常回调不得中断同帧其他 tween 的完成");
        }

        #endregion

        #region 重入安全 [REENTRANCY]



        #endregion

        #region 时间与延迟 [TIMING & DELAY]

        [Test]
        public void StartDelay_DefersProgress()
        {
            long id = CreatePositionTween(Vector3.zero, new Vector3(10f, 0f, 0f), 1f, startDelay: 1f);

            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);
            Assert.AreEqual(0f, _transform.position.x, 0.0001f, "延迟期内不推进");
            Assert.IsTrue(DefaultTweenEngine.TweenTask.IsAlive(id));

            DefaultTweenEngine.TweenTask.Update(0.6f, 0.6f); // 延迟耗尽 + 0.1s 推进
            Assert.AreEqual(1f, _transform.position.x, 0.0001f, "延迟结束后开始计时");

            DefaultTweenEngine.TweenTask.Update(1f, 1f);
            Assert.IsFalse(DefaultTweenEngine.TweenTask.IsAlive(id));
            Assert.AreEqual(10f, _transform.position.x, 0.0001f);
        }




        #endregion

        #region 参数校验 [VALIDATION]




        #endregion

        #region 循环模式 [CYCLE MODES]

        [Test]
        public void Cycles2_Restart_PlaysTwice_And_CallbacksOnceAtEnd()
        {
            int callbacks = 0;
            long id = CreatePositionTween(Vector3.zero, new Vector3(10f, 0f, 0f), 1f,
                cycles: 2, cycleMode: TweenUtility.ECycleMode.Restart, onComplete: () => callbacks++);

            DefaultTweenEngine.TweenTask.Update(1f, 1f); // 第 1 循环完成（dt 恰落边界 → 余量 0，帧值映射为下一循环起点）
            Assert.AreEqual(0, callbacks, "第 1 循环结束不回调");
            Assert.AreEqual(0f, _transform.position.x, 0.0001f, "边界帧（余量 0）写入第 2 循环起点");

            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f); // 第 2 循环半程
            Assert.AreEqual(5f, _transform.position.x, 0.0001f, "Restart 从头重放");

            DefaultTweenEngine.TweenTask.Update(0.6f, 0.6f);
            Assert.AreEqual(1, callbacks);
            Assert.AreEqual(10f, _transform.position.x, 0.0001f);
            Assert.IsFalse(DefaultTweenEngine.TweenTask.IsAlive(id));
        }





        #endregion

        #region 销毁目标 [DESTROYED TARGET]

        [Test]
        public void DestroyedTarget_KillsTween_WithoutCallback()
        {
            int callbacks = 0;
            long id = CreatePositionTween(Vector3.zero, new Vector3(10f, 0f, 0f), 1f,
                onComplete: () => callbacks++);

            DefaultTweenEngine.TweenTask.Update(0.25f, 0.25f);
            UnityEngine.Object.DestroyImmediate(_go);

            DefaultTweenEngine.TweenTask.Update(0.016f, 0.016f);

            Assert.AreEqual(0, callbacks, "目标销毁 = kill，不触发 OnComplete");
            Assert.IsFalse(DefaultTweenEngine.TweenTask.IsAlive(id));

            // 防止 TearDown 二次销毁
            _go = null;
            _transform = null;
        }



        #endregion

        #region 自定义与贝塞尔 [CUSTOM & BEZIER]




        #endregion

        #region 暂停与恢复 [PAUSE & RESUME]

        [Test]
        public void Pause_FreezesProgress_ResumeContinues()
        {
            int callbacks = 0;
            long id = CreatePositionTween(Vector3.zero, new Vector3(10f, 0f, 0f), 1f,
                onComplete: () => callbacks++);

            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);
            Assert.AreEqual(5f, _transform.position.x, 0.0001f);

            DefaultTweenEngine.TweenTask.Pause(id);
            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);
            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);
            Assert.AreEqual(5f, _transform.position.x, 0.0001f, "暂停期间进度冻结");
            Assert.AreEqual(0, callbacks, "暂停期间不完成");
            Assert.IsTrue(DefaultTweenEngine.TweenTask.IsAlive(id), "暂停不影响存活");

            DefaultTweenEngine.TweenTask.Resume(id);
            DefaultTweenEngine.TweenTask.Update(0.5f, 0.5f);
            Assert.AreEqual(10f, _transform.position.x, 0.0001f, "恢复后从冻结处继续");
            Assert.AreEqual(1, callbacks);
            Assert.IsFalse(DefaultTweenEngine.TweenTask.IsAlive(id));
        }




        #endregion

        #region 异步等待 [WAIT ASYNC]

        [Test]
        public void WaitAsync_CompletesWhenTweenCompletes()
        {
            int callbacks = 0;
            long id = CreatePositionTween(Vector3.zero, new Vector3(10f, 0f, 0f), 1f,
                onComplete: () => callbacks++);

            UniTask task = DefaultTweenEngine.TweenTask.WaitAsync(id, CancellationToken.None);
            Assert.AreEqual(1, DefaultTweenEngine.TweenTask.PendingAwaiterCount);

            DefaultTweenEngine.TweenTask.Update(2f, 2f); // 完成 → TrySetResult

            Assert.DoesNotThrow(() => task.GetAwaiter().GetResult(), "完成 → 正常返回");
            Assert.AreEqual(1, callbacks);
            Assert.AreEqual(0, DefaultTweenEngine.TweenTask.PendingAwaiterCount, "注册表无泄漏");
        }






        #endregion

        #region 规模 [SCALE]


        #endregion

        #region 构建助手 [BUILD HELPERS]

        private long CreatePositionTween(Vector3 start, Vector3 end, float duration,
            TweenEase ease = default, int cycles = 1,
            TweenUtility.ECycleMode cycleMode = TweenUtility.ECycleMode.Restart,
            float startDelay = 0f, bool useUnscaledTime = false, Action onComplete = null)
        {
            return CreatePositionTweenOn(_transform, start, end, duration, ease, cycles, cycleMode,
                startDelay, useUnscaledTime, onComplete);
        }

        private static long CreatePositionTweenOn(Transform target, Vector3 start, Vector3 end, float duration,
            TweenEase ease = default, int cycles = 1,
            TweenUtility.ECycleMode cycleMode = TweenUtility.ECycleMode.Restart,
            float startDelay = 0f, bool useUnscaledTime = false, Action onComplete = null)
        {
            var state = new DefaultTweenEngine.TweenState
            {
                Target = target,
                UnityObject = target,
                OperationType = DefaultTweenEngine.TweenOperationType.Position,
                Duration = duration,
                Ease = ease,
                Cycles = cycles,
                CycleMode = cycleMode,
                HasDelay = startDelay > 0f,
                StartDelay = startDelay,
                UseUnscaledTime = useUnscaledTime,
                OnComplete = onComplete,
                StartX = start.x, StartY = start.y, StartZ = start.z,
                EndX = end.x, EndY = end.y, EndZ = end.z,
            };
            return DefaultTweenEngine.TweenTask.Create(in state);
        }

        #endregion
    }
}
