using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using static Moirai.Atropos.LogHandler;

namespace Service.Save
{
    /// <summary>
    /// 存档处理器异步关闭用例（方案 W4.1）：关闭中拒绝新块操作、排空等待带预算、超时记 Fatal。
    /// </summary>
    public class SaveHandlerAsyncShutdownTests
    {
        private PlainSaveHandler _handler;
        private string _rootPath;
        private List<(ELogLevel Level, string Message)> _capturedLogs;

        [SetUp]
        public void SetUp()
        {
            _handler = new PlainSaveHandler();
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-shutdown-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_rootPath);
            SaveServiceHandler.s_OverrideBasePath = _rootPath;

            _capturedLogs = new List<(ELogLevel, string)>();
            LogUtility.onMessageLogged += CaptureLog;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= CaptureLog;
            SaveServiceHandler.s_OverrideBasePath = null;
            GameAppSettings.s_ServiceShutdownTimeoutForTests = null;
            try
            {
                if (Directory.Exists(_rootPath))
                {
                    Directory.Delete(_rootPath, true);
                }
            }
            catch
            {
                // 临时目录清理失败不影响用例结论
            }
        }

        private void CaptureLog(ELogLevel level, string message, Exception exception)
        {
            _capturedLogs.Add((level, message));
        }

        [Test]
        public async Task SaveBlockAsync_AfterShutdownRequest_Throws()
        {
            await _handler.OnShutdownAsync();

            Assert.ThrowsAsync<GameException>(async () =>
                await _handler.SaveBlockAsync(new ShutdownProbeData { Value = 1 }, "slot", "key"));
        }

        [Test]
        public async Task OnShutdownAsync_CompletesAfterPendingWriteDrains()
        {
            // 预热一个短写入：登记在途后立刻关闭，排空后关闭完成且令牌取消
            var coordinator = _handler.ShutdownCoordinatorForTests;
            using (coordinator.BeginOperation("ProbeWrite"))
            {
                UniTask shutdown = _handler.OnShutdownAsync();
                Assert.IsFalse(shutdown.GetAwaiter().IsCompleted, "在途未排空前关闭不得完成");
            }

            await _handler.OnShutdownAsync();
            Assert.IsTrue(coordinator.Token.IsCancellationRequested, "关闭完成后服务令牌必须取消");
        }

        [Test]
        public async Task OnShutdownAsync_Timeout_LogsFatalOnce()
        {
            GameAppSettings.s_ServiceShutdownTimeoutForTests = TimeSpan.FromMilliseconds(30);
            UtfLogExpect.Error();
            var coordinator = _handler.ShutdownCoordinatorForTests;

            AsyncShutdownCoordinator.InFlightScope stuck = coordinator.BeginOperation("StuckWrite");

            await _handler.OnShutdownAsync();
            stuck.Dispose();

            Assert.AreEqual(1, _capturedLogs.FindAll(l => l.Level == ELogLevel.Fatal &&
                    l.Message.Contains("drain budget")).Count,
                "超时兜底应记一次 Fatal");
        }

        /// <summary>块数据探针（无 <c>[Serializable]</c>，避免进 ProviderDropdown 候选）。</summary>
        private sealed class ShutdownProbeData
        {
            public int Value;
        }
    }
}
