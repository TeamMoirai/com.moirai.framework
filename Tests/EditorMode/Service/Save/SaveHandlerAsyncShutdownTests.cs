using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine.TestTools;
using static Moirai.Atropos.LogSink;

namespace Service.Save
{
    /// <summary>
    /// 存档处理器异步关闭用例：关闭后全异步入口同步拒绝、排空等待带预算、超时记 Fatal、复活后恢复可用。
    /// </summary>
    public class SaveHandlerAsyncShutdownTests
    {
        private PlainSaveBackend _handler;
        private string _rootPath;
        private List<(ELogLevel Level, string Message)> _capturedLogs;

        [SetUp]
        public void SetUp()
        {
            _handler = new PlainSaveBackend();
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-shutdown-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_rootPath);
            SaveBackend.s_OverrideBasePath = _rootPath;

            _capturedLogs = new List<(ELogLevel, string)>();
            LogUtility.onMessageLogged += CaptureLog;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= CaptureLog;
            SaveBackend.s_OverrideBasePath = null;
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

        [UnityTest]
        public IEnumerator SaveBlockAsync_AfterShutdownRequest_Throws() => AsyncTestSupport.WaitForTask(async () =>
        {
            await _handler.OnShutdownAsync(CancellationToken.None);

            await AsyncTestSupport.ThrowsAsync<GameException>(
                () => _handler.SaveBlockAsync(new ShutdownProbeData { Value = 1 }, "slot", "key"));
        });

        [UnityTest]
        public IEnumerator OnShutdownAsync_CompletesAfterPendingWriteDrains() => AsyncTestSupport.WaitForTask(async () =>
        {
            // 预热一个短写入：登记在途后立刻关闭，排空后关闭完成且令牌取消
            var coordinator = _handler.ShutdownCoordinatorForTests;
            using (coordinator.BeginOperation("ProbeWrite"))
            {
                UniTask shutdown = _handler.OnShutdownAsync(CancellationToken.None);
                Assert.IsFalse(shutdown.GetAwaiter().IsCompleted, "在途未排空前关闭不得完成");
            }

            await _handler.OnShutdownAsync(CancellationToken.None);
            Assert.IsTrue(coordinator.Token.IsCancellationRequested, "关闭完成后服务令牌必须取消");
        });

        private sealed class TelemetrySink : ITelemetrySink
        {
            public readonly List<TelemetryEvent> Events = new List<TelemetryEvent>();
            public void Report(in TelemetryEvent telemetryEvent) => Events.Add(telemetryEvent);
        }

        [UnityTest]
        public IEnumerator OnShutdownAsync_InnerDrainTimeout_ReportsTelemetry() => AsyncTestSupport.WaitForTask(async () =>
        {
            UtfLogExpect.Error();
            GameAppSettings.s_ServiceShutdownTimeoutForTests = TimeSpan.FromMilliseconds(30);
            var sink = new TelemetrySink();
            GameServices.SetTelemetrySink(sink);
            try
            {
                var coordinator = _handler.ShutdownCoordinatorForTests;
                AsyncShutdownCoordinator.InFlightScope stuck = coordinator.BeginOperation("StuckWrite");

                await _handler.OnShutdownAsync(CancellationToken.None);
                stuck.Dispose();

                Assert.AreEqual(1, sink.Events.Count, "内层排空超时须上报一次结构化遥测");
                Assert.AreEqual(ETelemetryEventKind.ServiceShutdownTimeout, sink.Events[0].Kind);
            }
            finally
            {
                GameServices.SetTelemetrySink(null);
            }
        });

        [UnityTest]
        public IEnumerator OnShutdownAsync_Timeout_LogsFatalOnce() => AsyncTestSupport.WaitForTask(async () =>
        {
            GameAppSettings.s_ServiceShutdownTimeoutForTests = TimeSpan.FromMilliseconds(30);
            UtfLogExpect.Error();
            var coordinator = _handler.ShutdownCoordinatorForTests;

            AsyncShutdownCoordinator.InFlightScope stuck = coordinator.BeginOperation("StuckWrite");

            await _handler.OnShutdownAsync(CancellationToken.None);
            stuck.Dispose();

            Assert.AreEqual(1, _capturedLogs.FindAll(l => l.Level == ELogLevel.Fatal &&
                    l.Message.Contains("drain budget")).Count,
                "超时兜底应记一次 Fatal");
        });

        [Test]
        public void SyncShutdown_ClosesCoordinatorAndCancelsToken()
        {
            var lifecycle = (IServiceLifecycle)_handler;
            lifecycle.Initialize();

            lifecycle.Destroy();

            var coordinator = _handler.ShutdownCoordinatorForTests;
            Assert.IsTrue(coordinator.IsShutdownRequested, "同步关闭必须立即封口在途登记");
            Assert.IsTrue(coordinator.Token.IsCancellationRequested, "同步关闭必须立即取消服务令牌");
        }

        [Test]
        public void RestoreEntitiesTracked_AfterShutdownRequest_RejectsSynchronously()
        {
            _handler.ShutdownCoordinatorForTests.RequestShutdown();
            var restore = (ISaveBackendEntityRestoreCapability)_handler;

            Assert.Throws<GameException>(() =>
                restore.RestoreEntitiesTrackedAsync("slot", "Slots", CancellationToken.None),
                "实体恢复全链须在读块前同步拒绝，不得靠分段读块间接拦住");
        }

        [UnityTest]
        public IEnumerator Initialize_AfterAsyncShutdown_AsyncOperationsWorkAgain() => AsyncTestSupport.WaitForTask(async () =>
        {
            await _handler.OnShutdownAsync(CancellationToken.None);
            var lifecycle = (IServiceLifecycle)_handler;
            lifecycle.Destroy();
            lifecycle.Initialize();

            await _handler.SaveBlockAsync(new ShutdownProbeData { Value = 7 }, "slot", "key");
            Assert.AreEqual(7, _handler.LoadBlock<ShutdownProbeData>("slot", "key").Value, "复活后的异步写入必须落地");
        });

        [TestCase("SaveBlock")]
        [TestCase("LoadBlock")]
        [TestCase("TryLoadBlock")]
        [TestCase("DeleteBlock")]
        [TestCase("TryDeleteSave")]
        [TestCase("TryDeleteSaveFolder")]
        [TestCase("TryDeleteAllSaveFiles")]
        [TestCase("GetSaveFiles")]
        [TestCase("MigrateSave")]
        [TestCase("UpsertRawBlocks")]
        [TestCase("ReadRawBlocks")]
        [TestCase("DeleteRawBlocks")]
        [TestCase("MergeRawBlocks")]
        [TestCase("WriteScreenshot")]
        public void AsyncEntry_AfterShutdownRequest_RejectsSynchronously(string entry)
        {
            _handler.ShutdownCoordinatorForTests.RequestShutdown();

            Assert.Throws<GameException>(() => InvokeAsyncEntry(entry), "关闭后异步入口须同步拒绝：" + entry);
        }

        /// <summary>
        /// 按名调用一条异步入口（入参取最小合法值；只为触发登记路径）。
        /// </summary>
        private UniTask InvokeAsyncEntry(string entry)
        {
            SavePaths paths = SavePathResolver.ResolveSavePaths("slot", "Slots");
            switch (entry)
            {
                case "SaveBlock":
                    return _handler.SaveBlockAsync(new ShutdownProbeData(), "slot", "key");
                case "LoadBlock":
                    return _handler.LoadBlockAsync<ShutdownProbeData>("slot", "key");
                case "TryLoadBlock":
                    return _handler.TryLoadBlockAsync<ShutdownProbeData>("slot", "key");
                case "DeleteBlock":
                    return _handler.DeleteBlockAsync("slot", "key");
                case "TryDeleteSave":
                    return _handler.TryDeleteSaveAsync("slot");
                case "TryDeleteSaveFolder":
                    return _handler.TryDeleteSaveFolderAsync("Slots");
                case "TryDeleteAllSaveFiles":
                    return _handler.TryDeleteAllSaveFilesAsync();
                case "GetSaveFiles":
                    return _handler.GetSaveFilesAsync();
                case "MigrateSave":
                    return _handler.MigrateSaveAsync("slot");
                case "UpsertRawBlocks":
                    return _handler.UpsertRawBlocksAsync(paths,
                        new List<SaveBlockEntry> { new SaveBlockEntry("key", 1, SaveBackendIds.JSON, Array.Empty<byte>()) },
                        CancellationToken.None);
                case "ReadRawBlocks":
                    return _handler.ReadRawBlocksAsync(paths, CancellationToken.None);
                case "DeleteRawBlocks":
                    return _handler.DeleteRawBlocksAsync(paths, new List<string> { "key" }, CancellationToken.None);
                case "MergeRawBlocks":
                    return _handler.MergeRawBlocksAsync(paths, null, new List<string> { "key" }, null, CancellationToken.None);
                case "WriteScreenshot":
                    return _handler.WriteScreenshotAsync(paths, Array.Empty<byte>(), CancellationToken.None);
                default:
                    throw new ArgumentOutOfRangeException(nameof(entry));
            }
        }

        /// <summary>
        /// 块数据探针（无 <c>[Serializable]</c>，避免进 ProviderDropdown 候选）。
        /// </summary>
        private sealed class ShutdownProbeData
        {
            public int Value;
        }
    }
}
