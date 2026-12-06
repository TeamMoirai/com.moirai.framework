using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using static Moirai.Atropos.LogHandler;

namespace Service.Save
{
    /// <summary>
    /// 存档处理器云同步泵用例（D3/D4 裁决落地）：登记触发调度并推送镜像最终内容、远端失败保留待同步并恢复后续传、关停后不排程、启动补传自愈上次会话余项、关停收尾直通回传。
    /// </summary>
    /// <remarks>
    /// 经 <see cref="SaveServiceHandler.InitializeForTests"/> 直接装配（Context 为空，跳过调试面板注册）； <br />
    /// 合并窗与退避注入零值跳过等待（等待路径的真实帧循环行为归 L2）；远端为内存 Fake（断网/恢复可编程）。
    /// </remarks>
    public class SaveServiceHandlerCloudSyncTests
    {
        private PlainSaveHandler _handler;
        private CloudSaveStorageBackend _backend;
        private FakeCloudKvStore _remote;
        private string _rootPath;
        private string _dataRoot;
        private List<(ELogLevel Level, string Message)> _capturedLogs;

        [SetUp]
        public void SetUp()
        {
            _handler = new PlainSaveHandler();
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-cloudsync-handler-" + Guid.NewGuid().ToString("N"));
            _dataRoot = Path.Combine(_rootPath, SaveServiceDefaults.DATA_FOLDER_NAME);
            Directory.CreateDirectory(Path.Combine(_dataRoot, "Slots"));
            SaveServiceHandler.s_OverrideBasePath = _rootPath;

            _remote = new FakeCloudKvStore();
            _backend = new CloudSaveStorageBackend { RemoteStore = _remote, Policy = ESaveSyncPolicy.Latest };
            _handler.StorageBackend = _backend;
            _handler.CloudSyncMergeWindow = TimeSpan.Zero;
            _handler.CloudSyncRetryBackoffInitial = TimeSpan.FromMilliseconds(20);

            _capturedLogs = new List<(ELogLevel, string)>();
            LogUtility.onMessageLogged += CaptureLog;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= CaptureLog;
            SaveServiceHandler.s_OverrideBasePath = null;
            // 尽力关停：取消泵的服务令牌，避免在途回传与临时目录清理竞争
            _handler?.ShutdownCoordinatorForTests.RequestShutdown();
            try
            {
                if (Directory.Exists(_rootPath))
                {
                    Directory.Delete(_rootPath, true);
                }
            }
            catch (IOException)
            {
                // 临时目录清理失败不影响用例结论
            }
        }

        private void CaptureLog(ELogLevel level, string message, Exception exception)
        {
            _capturedLogs.Add((level, message));
        }

        private string PathFor(string fileName)
        {
            return Path.Combine(_dataRoot, "Slots", fileName + ".sav");
        }

        [Test]
        public async Task ScheduledPump_UploadsMirrorFinalContent_DrainsPending()
        {
            _handler.InitializeForTests();

            // 登记即触发调度；同键连续写合并为一条意图（重放推送镜像当前内容）
            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 1 }, CancellationToken.None);
            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 2, 3 }, CancellationToken.None);

            bool drained = await _handler.ShutdownCoordinatorForTests.WaitDrainAsync(TimeSpan.FromSeconds(10));
            Assert.IsTrue(drained, "泵应排空");
            Assert.IsTrue(_remote.Entries.ContainsKey("Slots/slot1.sav"));
            CollectionAssert.AreEqual(new byte[] { 2, 3 }, _remote.Entries["Slots/slot1.sav"].Bytes, "泵推送的是镜像最终内容");
            Assert.IsFalse(_backend.HasPendingSync);
        }

        [Test]
        public async Task ScheduledPump_RemoteFailure_RetainsPendingAndCompletesAfterRecovery()
        {
            _handler.InitializeForTests();
            _remote.Offline = true;

            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 1 }, CancellationToken.None);
            bool drained = await _handler.ShutdownCoordinatorForTests.WaitDrainAsync(TimeSpan.FromMilliseconds(300));
            Assert.IsFalse(drained, "远端持续失败时泵保持重试（不假排空）");
            Assert.IsTrue(_backend.HasPendingSync, "失败保留待同步记录");
            Assert.Greater(_remote.WriteCallCount, 0, "泵在退避间隔内持续重试");

            _remote.Offline = false;
            drained = await _handler.ShutdownCoordinatorForTests.WaitDrainAsync(TimeSpan.FromSeconds(10));
            Assert.IsTrue(drained, "远端恢复后泵应排空");
            Assert.IsTrue(_remote.Entries.ContainsKey("Slots/slot1.sav"));
            Assert.IsFalse(_backend.HasPendingSync);
        }

        [Test]
        public async Task ScheduleCloudSync_AfterShutdownRequested_NoOperationRegistered()
        {
            await _handler.OnShutdownAsync();

            // 关停后登记回调仍可能到来（在途提交的收尾登记）：调度必须拒绝，不得向已封口的协调员登记在途
            Assert.DoesNotThrow(() => _handler.ScheduleCloudSync());
            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 1 }, CancellationToken.None);
            Assert.AreEqual(0, _handler.ShutdownCoordinatorForTests.InFlightCount);
            Assert.IsTrue(_backend.HasPendingSync, "意图保留在集合内，下次启动补传");
        }

        [Test]
        public async Task InitializeForTests_JournalFromLastSession_StartupPumpReplays()
        {
            // 模拟上次会话强退留下的待同步日志与镜像（意图先于数据落盘的产物）
            File.WriteAllBytes(PathFor("slot1"), new byte[] { 7, 7, 7 });
            File.WriteAllText(CloudSyncPendingJournal.ResolvePath(_dataRoot), "U\tSlots/slot1.sav\n", new UTF8Encoding(false));

            _handler.InitializeForTests();

            // 维护段在后台线程装载日志并调度补传泵：轮询远端直至意图被推送（维护段不在途登记内，排空判据不覆盖）
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            while (!_remote.Entries.ContainsKey("Slots/slot1.sav") && DateTime.UtcNow < deadline)
            {
                await UniTask.Yield();
            }

            Assert.IsTrue(_remote.Entries.ContainsKey("Slots/slot1.sav"), "上次会话的意图经启动补传推送");
            CollectionAssert.AreEqual(new byte[] { 7, 7, 7 }, _remote.Entries["Slots/slot1.sav"].Bytes);
            Assert.IsFalse(_backend.HasPendingSync, "启动补传后待同步排空");
        }

        [Test]
        public async Task OnShutdownAsync_WithPendingIntents_FlushesWithinBudgetThenDrains()
        {
            _handler.InitializeForTests();

            // 存档后立刻退出（合并窗已注入零值）：收尾直通回传应在排空前完成
            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 4, 5, 6 }, CancellationToken.None);

            await _handler.OnShutdownAsync();

            Assert.IsTrue(_remote.Entries.ContainsKey("Slots/slot1.sav"), "关停收尾把待同步变更回传远端");
            CollectionAssert.AreEqual(new byte[] { 4, 5, 6 }, _remote.Entries["Slots/slot1.sav"].Bytes);
            Assert.IsFalse(_backend.HasPendingSync);
            Assert.AreEqual(0, _handler.ShutdownCoordinatorForTests.InFlightCount, "排空完成");
        }

        [Test]
        public async Task OnShutdownAsync_FlushBudgetExceeded_PendingKeptForNextSession()
        {
            _handler.InitializeForTests();
            _remote.Offline = true;
            GameAppSettings.s_ServiceShutdownTimeoutForTests = TimeSpan.FromMilliseconds(200);

            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 1 }, CancellationToken.None);

            await _handler.OnShutdownAsync();

            Assert.IsTrue(_backend.HasPendingSync, "超预算的回传被取消，记录保留——下次启动补传（镜像已提交不丢档）");
            Assert.AreEqual(0, _handler.ShutdownCoordinatorForTests.InFlightCount, "取消后仍完成排空收口");
            Assert.IsTrue(_capturedLogs.Exists(entry => entry.Level == ELogLevel.Fatal), "超预算记 Fatal");
        }

        #region 拉取对账 [PULL / RECONCILE]

        [Test]
        public async Task SynchronizeAsync_PushesThenPullsRemoteSaves()
        {
            _handler.InitializeForTests();

            // 远端已有他机存档（新）+ 本机待同步存档（旧）——Latest 下推送本机旧档（意图驱动），远端新档拉取刷新镜像
            _remote.Seed("Slots/remote.sav", new byte[] { 9, 9 }, DateTime.UtcNow);
            _backend.WriteAtomic(PathFor("local"), new byte[] { 1 }, CancellationToken.None);

            SaveService.Internal_UseHandler(_handler);
            try
            {
                await SaveService.SynchronizeAsync(CancellationToken.None);
            }
            finally
            {
                SaveService.Internal_UseHandler(null);
            }

            Assert.IsTrue(_remote.Entries.ContainsKey("Slots/local.sav"), "推送：本机待同步变更先于拉取上云");
            Assert.IsTrue(File.Exists(PathFor("remote")), "拉取：远端存档落地本地镜像");
            CollectionAssert.AreEqual(new byte[] { 9, 9 }, File.ReadAllBytes(PathFor("remote")));
            Assert.IsFalse(_backend.HasPendingSync);
        }

        [Test]
        public async Task SynchronizeAsync_RemoteListingFails_CompletesWithoutThrow()
        {
            _handler.InitializeForTests();
            _remote.Offline = true;

            SaveService.Internal_UseHandler(_handler);
            try
            {
                await SaveService.SynchronizeAsync(CancellationToken.None);
            }
            finally
            {
                SaveService.Internal_UseHandler(null);
            }

            // 列举失败逐段降级不抛；本地读写不受影响
            Assert.IsTrue(_backend.HasPendingSync || _remote.Entries.Count == 0);
        }

        #endregion
    }
}
