using Moirai.Atropos;
using NUnit.Framework;
using UnityEngine;
using App = Moirai.Atropos.GameApp;

namespace Kernel.GameApp
{
    /// <summary>
    /// <see cref="GameApp"/> 运行态契约测试： 暂停引用计数（<c>PauseGame</c> / <c>ResumeGame</c> / <c>IsGamePaused</c>）与期望速度（ <br />
    /// <c>GameSpeed</c> <br />
    /// / <c>ResetGameSpeed</c>）。
    /// </summary>
    /// <remarks>
    /// 全部经 public 门面驱动，不碰私有计数——要锁的是外部可见行为，不是实现细节。 <br />
    /// 暂停判据落在引擎 <c>Time.timeScale</c> 上，夹具因此会写引擎全局状态（编辑模式下改的是 Project Settings &gt; Time 那份）；SetUp/TearDown 双向复位， <br />
    /// 不清理会污染编辑器与后续用例。 <br />
    /// 不调 <c>GameApp.Initialize</c> / <c>Shutdown</c>：它们会注入 PlayerLoop、物化宿主并关停真实服务世界，编辑器里代价大且不可逆。
    /// </remarks>
    public class GameAppRuntimeStateTests
    {
        private const float Tolerance = 1e-4f;

        private float _originalGameSpeed;
        private float _originalTimeScale;

        [SetUp]
        public void SetUp()
        {
            _originalGameSpeed = App.GameSpeed;
            _originalTimeScale = Time.timeScale;

            // 复位到确定基线：计数 0、期望速度 1。编辑模式下 Initialize 从不运行，静态字段本该是
            // 声明时的初值，但仍显式复位——同域内的其它用例或上一轮的残留都可能改过它。
            while (App.IsGamePaused) App.ResumeGame();
            App.GameSpeed = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            while (App.IsGamePaused) App.ResumeGame();
            App.GameSpeed = _originalGameSpeed;

            // 门面只保证「未暂停时 timeScale == GameSpeed」；实况可能被绕过门面的写入分叉过，
            // 故时间戳单独还原，恢复进夹具时的原样
            Time.timeScale = _originalTimeScale;
        }

        #region 前置条件 [PRECONDITION]


        #endregion

        #region 暂停引用计数 [PAUSE REFERENCE COUNT]


        [Test]
        public void PauseGame_NestedSources_OnlyLastResumeRestoresSpeed()
        {
            App.PauseGame(); // 弹窗
            App.PauseGame(); // 切后台
            App.PauseGame(); // 剧情过场

            App.ResumeGame();
            App.ResumeGame();

            Assert.IsTrue(App.IsGamePaused, "还有一层未配对");
            Assert.AreEqual(0f, Time.timeScale, Tolerance, "前两层 Resume 不该回速");

            App.ResumeGame();

            Assert.IsFalse(App.IsGamePaused);
            Assert.AreEqual(1f, Time.timeScale, Tolerance);
        }


        [Test]
        public void ResumeGame_AtZeroDepth_IsNoOp()
        {
            App.GameSpeed = 0.5f;

            App.ResumeGame();
            App.ResumeGame();

            Assert.IsFalse(App.IsGamePaused);
            Assert.AreEqual(0.5f, App.GameSpeed, Tolerance);
            Assert.AreEqual(0.5f, Time.timeScale, Tolerance, "计数已 0 时不该把速度拉回任何初值");
        }


        #endregion

        #region 期望速度 [EXPECTED SPEED]

        [Test]
        public void GameSpeed_WhilePaused_UpdatesTargetWithoutTouchingEngine()
        {
            App.PauseGame();

            App.GameSpeed = 8f;

            Assert.AreEqual(8f, App.GameSpeed, Tolerance, "期望速度即时可读");
            Assert.AreEqual(0f, Time.timeScale, Tolerance, "暂停优先于速度设定");

            App.ResumeGame();
            Assert.AreEqual(8f, Time.timeScale, Tolerance, "计数归零时重放暂停期间的写入");
        }



        #endregion

        #region 关闭态契约 [POST-SHUTDOWN CONTRACT]


        #endregion
    }
}
