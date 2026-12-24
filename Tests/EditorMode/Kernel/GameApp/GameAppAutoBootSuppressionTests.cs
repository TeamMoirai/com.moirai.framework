using NUnit.Framework;
using App = Moirai.Atropos.GameApp;

namespace Kernel.GameApp
{
    /// <summary>
    /// 验证 <see cref="App"/> 自启动门：玩家测试宿主抑制自启时不拉起世界，正常会话与编辑器会话保持自启。
    /// </summary>
    public class GameAppAutoBootSuppressionTests
    {
        private bool _originalIsShutdown;

        [SetUp]
        public void SetUp()
        {
            _originalIsShutdown = App.IsShutdown;
            App.IsShutdown = true;
            App.Internal_SetAutoBootSuppressed(false);
        }

        [TearDown]
        public void TearDown()
        {
            App.Internal_SetAutoBootSuppressed(false);
            App.IsShutdown = _originalIsShutdown;
        }

        [Test]
        public void AutoBootSuppression_ToggleControlsAutoBootGate()
        {
            Assert.IsTrue(App.CanAutoBoot, "待启动宿主未抑制时允许自启");

            App.Internal_SetAutoBootSuppressed(true);
            Assert.IsFalse(App.CanAutoBoot, "测试玩家抑制自启后不得进入自动启动");

            App.Internal_SetAutoBootSuppressed(false);
            Assert.IsTrue(App.CanAutoBoot, "解除抑制后恢复自启许可");
        }

        [Test]
        public void AlreadyRunningHost_NotEligibleForAutoBoot()
        {
            App.Internal_SetAutoBootSuppressed(false);
            App.IsShutdown = false;
            Assert.IsFalse(App.CanAutoBoot, "已在线宿主不得重复自启");
        }
    }
}
