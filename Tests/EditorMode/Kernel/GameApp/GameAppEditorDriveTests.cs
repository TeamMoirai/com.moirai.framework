using Moirai.Atropos;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using App = Moirai.Atropos.GameApp;

namespace Kernel.GameApp
{
    /// <summary>
    /// <see cref="App"/> 在编辑态运行的契约：不挂 PlayerLoop、由编辑器更新泵推进，进 Play 与脚本重载前自动关停。
    /// </summary>
    /// <remarks>
    /// 只走 <c>App.Initialize</c> 不走 <c>Boot</c>：服务世界不装配，关停就不会碰到真实服务。 <br />
    /// 前提是 <see cref="App"/> 在本域内未启动，SetUp 断死。
    /// </remarks>
    public class GameAppEditorDriveTests
    {
        private GameTimeSource _originalClock;

        [SetUp]
        public void SetUp()
        {
            Assert.IsTrue(App.IsShutdown, "GameApp 在本域内是在线态：关停会碰到真实服务世界，本套件的隔离前提不成立");
            Assert.IsFalse(PlayerLoopInjector.IsInjected, "编辑器循环里挂着框架标记，本套件的前提不成立");
            _originalClock = GameTime.Handler;
        }

        [TearDown]
        public void TearDown()
        {
            App.Shutdown();
            GameTime.Handler = _originalClock;
        }

        [Test]
        public void Initialize_InEditMode_RunsOnEditorPump_WithoutPlayerLoop()
        {
            App.Initialize();

            Assert.IsFalse(App.IsShutdown);
            Assert.IsTrue(App.IsEditorDriven);
            Assert.IsTrue(PlayerLoopDriver.IsEditorPumpRunning);
            Assert.IsFalse(PlayerLoopInjector.IsInjected);
            Assert.IsTrue(PlayerLoopDriver.HasControllableClock);
        }

        [Test]
        public void EditorTick_InEditMode_RunsFrameSubscribers()
        {
            App.Initialize();
            int updates = 0;
            App.AddUpdateListener(() => updates++);

            PlayerLoopDriver.EditorTick();
            PlayerLoopDriver.EditorTick();

            Assert.AreEqual(2, updates);
        }

        [Test]
        public void Shutdown_InEditMode_StopsEditorPump_AndRestoresClock()
        {
            var previous = new StubClock();
            GameTime.Handler = previous;
            App.Initialize();

            App.Shutdown();

            Assert.IsTrue(App.IsShutdown);
            Assert.IsFalse(App.IsEditorDriven);
            Assert.IsFalse(PlayerLoopDriver.IsEditorPumpRunning);
            Assert.AreSame(previous, GameTime.Handler);
        }

        [Test]
        public void ExitingEditMode_ShutsDownEditorInstance()
        {
            App.Initialize();

            App.HandlePlayModeStateChanged(PlayModeStateChange.ExitingEditMode);

            Assert.IsTrue(App.IsShutdown);
            Assert.IsFalse(App.IsEditorDriven);
        }

        [Test]
        public void BeforeAssemblyReload_ShutsDownEditorInstance()
        {
            App.Initialize();

            App.HandleBeforeAssemblyReload();

            Assert.IsTrue(App.IsShutdown);
            Assert.IsFalse(App.IsEditorDriven);
        }

        [Test]
        public void ExitingEditMode_WhenAlreadyShutdown_IsNoOp()
        {
            App.HandlePlayModeStateChanged(PlayModeStateChange.ExitingEditMode);
            App.HandleBeforeAssemblyReload();

            Assert.IsTrue(App.IsShutdown);
            Assert.IsFalse(PlayerLoopDriver.IsEditorPumpRunning);
        }

        private sealed class StubClock : GameTimeSource
        {
            public override double ScaledNow => 0d;
            public override double UnscaledNow => 0d;
        }
    }
}
