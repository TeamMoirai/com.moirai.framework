using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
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
    /// 存档处理器云同步泵用例：登记触发调度并推送镜像最终内容、远端失败保留待同步并恢复后续传、关停后不排程、启动补传自愈上次会话余项、关停收尾直通回传。
    /// </summary>
    /// <remarks>
    /// 经 <see cref="SaveBackend.InitializeForTests"/> 直接装配（Context 为空，跳过调试面板注册）； <br />
    /// 合并窗与退避注入零值跳过等待（等待路径的真实帧循环行为归 L2）；远端为内存 Fake（断网/恢复可编程）。 <br />
    /// 统一经 <c>[UnityTest]</c> 协程泵 <c>UniTask.ToCoroutine</c> 执行 async 主体：泵与排空等待的续体在真实 PlayerLoop 上收敛，
    /// <c>async Task</c> 裸续体落线程池会把 <see cref="GameServices.SetAppServiceForTests"/> 的主线程断言与排空时序打穿。
    /// </remarks>
    public class SaveBackendCloudSyncTests
    {
        private PlainSaveBackend _handler;
        private CloudSaveStorageBackend _backend;
        private FakeCloudKvStore _remote;
        private string _rootPath;
        private string _dataRoot;
        private List<(ELogLevel Level, string Message)> _capturedLogs;

        [SetUp]
        public void SetUp()
        {
            _handler = new PlainSaveBackend();
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-cloudsync-handler-" + Guid.NewGuid().ToString("N"));
            _dataRoot = Path.Combine(_rootPath, SaveServiceDefaults.DATA_FOLDER_NAME);
            Directory.CreateDirectory(Path.Combine(_dataRoot, "Slots"));
            SaveBackend.s_OverrideBasePath = _rootPath;

            _remote = new FakeCloudKvStore();
            _backend = new CloudSaveStorageBackend { RemoteStore = _remote, Policy = ESaveSyncPolicy.Latest };
            _handler.StorageBackend = _backend;
            // 合并窗不能用 0：登记先于镜像落盘（意图先于数据），0 窗口会让泵在线程池上抢在
            // Mirror.WriteAtomic 之前回放 → FileNotFound 丢弃意图（生产 1s 窗口下镜像必然已写完，语义见
            // 风险表）。测试取 50ms 真实窗口：重放前镜像必然已提交，又不拖慢用例。
            _handler.CloudSyncMergeWindow = TimeSpan.FromMilliseconds(50);
            _handler.CloudSyncRetryBackoffInitial = TimeSpan.FromMilliseconds(20);

            _capturedLogs = new List<(ELogLevel, string)>();
            LogUtility.onMessageLogged += CaptureLog;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= CaptureLog;
            SaveBackend.s_OverrideBasePath = null;
            GameAppSettings.s_ServiceShutdownTimeoutForTests = null;
            // 尽力关停：取消泵的服务令牌，避免在途回传与临时目录清理竞争
            _handler?.ShutdownCoordinatorForTests.RequestShutdown();
            SaveService.Internal_UseHandler(null);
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

        /// <summary>
        /// EditMode 无 SynchronizationContext：泵与排空等待的续体必须经协程泵在真实 PlayerLoop 上收敛（同款写法见 SaveCloudStorageBackendTests）。
        /// </summary>
        private static IEnumerator WaitForTask(Func<UniTask> body) => UniTask.ToCoroutine(async () => await body());

        [UnityTest]
        public IEnumerator ScheduledPump_UploadsMirrorFinalContent_DrainsPending() => WaitForTask(async () =>
        {
            _handler.InitializeForTests();

            // 登记即触发调度；同键连续写合并为一条意图（重放推送镜像当前内容）
            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 1 }, CancellationToken.None);
            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 2, 3 }, CancellationToken.None);

            bool drained = await _handler.ShutdownCoordinatorForTests.WaitDrainAsync(TimeSpan.FromSeconds(10), CancellationToken.None);
            Assert.IsTrue(drained, "泵应排空");
            Assert.IsTrue(_remote.Entries.ContainsKey("Slots/slot1.sav"));
            CollectionAssert.AreEqual(new byte[] { 2, 3 }, _remote.Entries["Slots/slot1.sav"].Bytes, "泵推送的是镜像最终内容");
            Assert.IsFalse(_backend.HasPendingSync);
        });

        [UnityTest]
        public IEnumerator ScheduledPump_RemoteFailure_RetainsPendingAndCompletesAfterRecovery() => WaitForTask(async () =>
        {
            _handler.InitializeForTests();
            _remote.Offline = true;

            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 1 }, CancellationToken.None);

            // 失败退避窗口：让泵在 300ms 内真实重试若干次（续体经协程泵推进）
            var deadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(300);
            while (DateTime.UtcNow < deadline)
            {
                await UniTask.Yield();
            }

            Assert.IsFalse(_handler.ShutdownCoordinatorForTests.InFlightCount == 0 && !_backend.HasPendingSync,
                "远端持续失败时泵保持重试（不假排空）");
            Assert.IsTrue(_backend.HasPendingSync, "失败保留待同步记录");
            Assert.Greater(_remote.WriteCallCount, 0, "泵在退避间隔内持续重试");

            _remote.Offline = false;
            bool drained = await _handler.ShutdownCoordinatorForTests.WaitDrainAsync(TimeSpan.FromSeconds(10), CancellationToken.None);
            Assert.IsTrue(drained, "远端恢复后泵应排空");
            Assert.IsTrue(_remote.Entries.ContainsKey("Slots/slot1.sav"));
            Assert.IsFalse(_backend.HasPendingSync);
        });

        [UnityTest]
        public IEnumerator ScheduleCloudSync_AfterShutdownRequested_NoOperationRegistered() => WaitForTask(async () =>
        {
            await _handler.OnShutdownAsync(CancellationToken.None);

            // 关停后登记回调仍可能到来（在途提交的收尾登记）：调度必须拒绝，不得向已封口的协调员登记在途
            Assert.DoesNotThrow(() => _handler.ScheduleCloudSync());
            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 1 }, CancellationToken.None);
            Assert.AreEqual(0, _handler.ShutdownCoordinatorForTests.InFlightCount);
            Assert.IsTrue(_backend.HasPendingSync, "意图保留在集合内，下次启动补传");
        });

        [UnityTest]
        public IEnumerator InitializeForTests_JournalFromLastSession_StartupPumpReplays() => WaitForTask(async () =>
        {
            // 模拟上次会话强退留下的待同步日志与镜像（意图先于数据落盘的产物）
            File.WriteAllBytes(PathFor("slot1"), new byte[] { 7, 7, 7 });
            File.WriteAllText(CloudSyncPendingJournal.ResolvePath(_dataRoot), "U\tSlots/slot1.sav\n", new UTF8Encoding(false));

            _handler.InitializeForTests();

            // 维护段在后台线程装载日志并调度补传泵：帧循环轮询远端直至意图被推送（维护段不在途登记内，排空判据不覆盖）
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            // 同时等意图清空：远端写入与待同步移除之间有窄窗，只看远端会在高负载下抢跑
            while ((!_remote.Entries.ContainsKey("Slots/slot1.sav") || _backend.HasPendingSync) && DateTime.UtcNow < deadline)
            {
                await UniTask.Yield();
            }

            Assert.IsTrue(_remote.Entries.ContainsKey("Slots/slot1.sav"), "上次会话的意图经启动补传推送");
            CollectionAssert.AreEqual(new byte[] { 7, 7, 7 }, _remote.Entries["Slots/slot1.sav"].Bytes);
            Assert.IsFalse(_backend.HasPendingSync, "启动补传后待同步排空");
        });

        [UnityTest]
        public IEnumerator OnShutdownAsync_WithPendingIntents_FlushesWithinBudgetThenDrains() => WaitForTask(async () =>
        {
            _handler.InitializeForTests();

            // 存档后立刻退出（合并窗已注入零值）：收尾直通回传应在排空前完成
            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 4, 5, 6 }, CancellationToken.None);

            await _handler.OnShutdownAsync(CancellationToken.None);

            Assert.IsTrue(_remote.Entries.ContainsKey("Slots/slot1.sav"), "关停收尾把待同步变更回传远端");
            CollectionAssert.AreEqual(new byte[] { 4, 5, 6 }, _remote.Entries["Slots/slot1.sav"].Bytes);
            Assert.IsFalse(_backend.HasPendingSync);
            Assert.AreEqual(0, _handler.ShutdownCoordinatorForTests.InFlightCount, "排空完成");
        });

        [UnityTest]
        public IEnumerator OnShutdownAsync_FlushBudgetExceeded_PendingKeptForNextSession() => WaitForTask(async () =>
        {
            _handler.InitializeForTests();
            _remote.Offline = true;
            GameAppSettings.s_ServiceShutdownTimeoutForTests = TimeSpan.FromMilliseconds(200);

            _backend.WriteAtomic(PathFor("slot1"), new byte[] { 1 }, CancellationToken.None);

            // 预算超限的 Fatal 会走 Unity Error 通道：先登记预期，否则被当作未处理错误判挂
            LogAssert.Expect(UnityEngine.LogType.Error, new Regex("drain budget exceeded"));
            await _handler.OnShutdownAsync(CancellationToken.None);

            Assert.IsTrue(_backend.HasPendingSync, "超预算的回传被取消，记录保留——下次启动补传（镜像已提交不丢档）");
            Assert.AreEqual(0, _handler.ShutdownCoordinatorForTests.InFlightCount, "取消后仍完成排空收口");
            Assert.IsTrue(_capturedLogs.Exists(entry => entry.Level == ELogLevel.Fatal), "超预算记 Fatal");
        });

        #region 拉取对账 [PULL / RECONCILE]

        [UnityTest]
        public IEnumerator SynchronizeAsync_PushesThenPullsRemoteSaves() => WaitForTask(async () =>
        {
            _handler.InitializeForTests();

            // 远端已有他机存档（新）+ 本机待同步存档（旧）——Latest 下推送本机旧档（意图驱动），远端新档拉取刷新镜像
            _remote.Seed("Slots/remote.sav", new byte[] { 9, 9 }, DateTime.UtcNow);
            _backend.WriteAtomic(PathFor("local"), new byte[] { 1 }, CancellationToken.None);

            // UseHandler 有主线程断言：注入在 await 前（同步段），回收在泵续体回主线程后
            SaveService.Internal_UseHandler(_handler);
            await SaveService.SynchronizeAsync(CancellationToken.None);
            await UniTask.Yield();
            SaveService.Internal_UseHandler(null);

            Assert.IsTrue(_remote.Entries.ContainsKey("Slots/local.sav"), "推送：本机待同步变更先于拉取上云");
            Assert.IsTrue(File.Exists(PathFor("remote")), "拉取：远端存档落地本地镜像");
            CollectionAssert.AreEqual(new byte[] { 9, 9 }, File.ReadAllBytes(PathFor("remote")));
            Assert.IsFalse(_backend.HasPendingSync);
        });

        [UnityTest]
        public IEnumerator SynchronizeAsync_RemoteListingFails_CompletesWithoutThrow() => WaitForTask(async () =>
        {
            _handler.InitializeForTests();
            _remote.Offline = true;

            SaveService.Internal_UseHandler(_handler);
            await SaveService.SynchronizeAsync(CancellationToken.None);
            await UniTask.Yield();
            SaveService.Internal_UseHandler(null);

            // 列举失败逐段降级不抛；本地读写不受影响
            Assert.IsTrue(_backend.HasPendingSync || _remote.Entries.Count == 0);
        });

        #endregion
    }
}
