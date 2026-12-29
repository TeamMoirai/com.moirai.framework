using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Text;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Moirai.Atropos.LogSink;

namespace Service.Save
{
    /// <summary>
    /// 内存 Fake 远端 KV（时钟偏移模拟云端权威时钟偏差；故障注入模拟离线/远端失败）。
    /// </summary>
    internal sealed class FakeCloudKvStore : CloudSaveKvStore
    {
        public readonly Dictionary<string, CloudKvEntry> Entries = new Dictionary<string, CloudKvEntry>(StringComparer.Ordinal);
        public TimeSpan ClockOffset;
        public bool Offline;
        public int FailNextOperations;

        /// <summary>单调修订号发生器（远端写入递增；版本通道裁决依据）。</summary>
        public long NextVersion;

        /// <summary>远端写调用计数（冷却抑制断言用）。</summary>
        public int WriteCallCount;

        /// <summary>仅写路径离线（读可达——镜像独有回传场景注入）。</summary>
        public bool WritesOffline;

        /// <summary>最近一次前缀枚举请求（前缀下推断言用；null = 未走前缀重载）。</summary>
        public string LastEnumeratePrefix;

        private DateTime Now => DateTime.UtcNow + ClockOffset;

        private void ThrowIfUnavailable()
        {
            if (FailNextOperations > 0)
            {
                FailNextOperations--;
                throw new IOException("fake cloud failure (injected)");
            }

            if (Offline)
            {
                throw new IOException("fake cloud offline");
            }
        }

        public void Seed(string key, byte[] bytes, DateTime lastWriteTimeUtc, long version = 0L)
        {
            Entries[key] = new CloudKvEntry(bytes, lastWriteTimeUtc, version);
        }

        public override UniTask<CloudKvEntry?> ReadAsync(string key, CancellationToken cancellationToken)
        {
            ThrowIfUnavailable();
            return UniTask.FromResult(Entries.TryGetValue(key, out CloudKvEntry entry) ? (CloudKvEntry?)entry : null);
        }

        public override UniTask<bool> ExistsAsync(string key, CancellationToken cancellationToken)
        {
            ThrowIfUnavailable();
            return UniTask.FromResult(Entries.ContainsKey(key));
        }

        public override UniTask<long> WriteAsync(string key, byte[] bytes, CancellationToken cancellationToken)
        {
            WriteCallCount++;
            if (WritesOffline)
            {
                throw new IOException("fake cloud write offline");
            }

            ThrowIfUnavailable();
            long version = ++NextVersion;
            Entries[key] = new CloudKvEntry(bytes, Now, version);
            return UniTask.FromResult(version);
        }

        public override UniTask DeleteAsync(string key, CancellationToken cancellationToken)
        {
            ThrowIfUnavailable();
            Entries.Remove(key);
            return UniTask.CompletedTask;
        }

        public override UniTask<CloudKvEntryInfo[]> EnumerateAsync(CancellationToken cancellationToken)
        {
            ThrowIfUnavailable();
            var infos = new List<CloudKvEntryInfo>(Entries.Count);
            foreach (KeyValuePair<string, CloudKvEntry> pair in Entries)
            {
                infos.Add(new CloudKvEntryInfo(pair.Key, pair.Value.Bytes.LongLength, pair.Value.LastWriteTimeUtc, pair.Value.Version));
            }

            return UniTask.FromResult(infos.ToArray());
        }

        public override UniTask<CloudKvEntryInfo[]> EnumerateAsync(string prefix, CancellationToken cancellationToken)
        {
            LastEnumeratePrefix = prefix;
            return base.EnumerateAsync(prefix, cancellationToken);
        }
    }
    /// <summary>
    /// 云存档一体测试：写双发、读策略裁决矩阵（Latest/LocalWins/CloudWins/Custom）、单侧对齐、离线降级、待回传 backfill 重放、枚举并集、同步原语镜像直通、云端键规范化。
    /// </summary>
    /// <remarks>
    /// 远端为内存 Fake（含时钟偏移与故障注入；internal 且非 <c>[Serializable]</c>，避免 ProviderDropdown 扫描污染）； <br />
    /// 本地镜像落临时目录（<c>s_OverrideBasePath</c>），时间戳经 <c>File.SetLastWriteTimeUtc</c> 显式控制。
    /// </remarks>
    public class SaveCloudStorageBackendTests
    {
        /// <summary>
        /// 测试裁决器（固定决策注入）。
        /// </summary>
        private sealed class FixedResolver : SaveSyncConflictResolver
        {
            public ESaveSyncDecision Decision;

            public override ESaveSyncDecision Resolve(string key, SaveSyncEntryInfo localEntry, SaveSyncEntryInfo remoteEntry)
            {
                return Decision;
            }
        }

        private const string TestFolder = "Slots";
        private static readonly byte[] s_LocalBytes = { 1, 2, 3, 4 };
        private static readonly byte[] s_RemoteBytes = { 9, 8, 7, 6, 5 };
        private static readonly DateTime s_TimeOld = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime s_TimeNew = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

        private CloudSaveStorageBackend _backend;
        private FakeCloudKvStore _remote;
        private string _rootPath;
        private string _directoryPath;
        private List<(ELogLevel Level, string Message)> _capturedLogs;

        [SetUp]
        public void SetUp()
        {
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-cloud-tests-" + Guid.NewGuid().ToString("N"));
            _directoryPath = Path.Combine(_rootPath, SaveServiceDefaults.DATA_FOLDER_NAME, TestFolder) + Path.DirectorySeparatorChar;
            Directory.CreateDirectory(_directoryPath);
            SaveBackend.s_OverrideBasePath = _rootPath;

            _remote = new FakeCloudKvStore();
            _backend = new CloudSaveStorageBackend
            {
                RemoteStore = _remote,
                Policy = ESaveSyncPolicy.Latest,
            };

            _capturedLogs = new List<(ELogLevel, string)>();
            LogUtility.onMessageLogged += CaptureLog;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= CaptureLog;
            SaveBackend.s_OverrideBasePath = null;
            try
            {
                if (Directory.Exists(_rootPath))
                {
                    Directory.Delete(_rootPath, true);
                }
            }
            catch (IOException)
            {
                // 临时目录清理失败不影响测试结论
            }
        }

        private void CaptureLog(ELogLevel level, string message, Exception exception)
        {
            _capturedLogs.Add((level, message));
        }

        /// <summary>
        /// 为随后一条 Warning 日志声明 UTF 预期（仅 DefaultLogSink 同步链路下 UTF 可见）。
        /// </summary>
        private static void ExpectWarningLogForUtf()
        {
            UtfLogExpect.Warning();
        }

        /// <summary>
        /// 目标槽位的本地完整路径。
        /// </summary>
        private string PathFor(string fileName)
        {
            return Path.Combine(_directoryPath, fileName + ".sav");
        }

        /// <summary>
        /// 目标槽位的云端键。
        /// </summary>
        private static string KeyFor(string fileName)
        {
            return TestFolder + "/" + fileName + ".sav";
        }

        /// <summary>
        /// 写入本地镜像并显式盖章时间戳。
        /// </summary>
        private void WriteMirror(string fileName, byte[] bytes, DateTime lastWriteTimeUtc)
        {
            string path = PathFor(fileName);
            File.WriteAllBytes(path, bytes);
            File.SetLastWriteTimeUtc(path, lastWriteTimeUtc);
        }

        /// <summary>
        /// 写入镜像版本 sidecar（<c>{file}.cloudver</c>）并把 sidecar mtime 与镜像 mtime 对齐（干净态）。
        /// </summary>
        private void WriteMirrorVersionSidecar(string fileName, long version)
        {
            string path = PathFor(fileName);
            string sidecarPath = path + ".cloudver";
            File.WriteAllBytes(sidecarPath, BitConverter.GetBytes(version));
            File.SetLastWriteTimeUtc(sidecarPath, File.GetLastWriteTimeUtc(path));
        }

        /// <summary>
        /// 读取镜像版本 sidecar（不存在返回 0）。
        /// </summary>
        private static long ReadMirrorVersionSidecar(string filePath)
        {
            string sidecarPath = filePath + ".cloudver";
            return File.Exists(sidecarPath) ? BitConverter.ToInt64(File.ReadAllBytes(sidecarPath), 0) : 0L;
        }

        /// <summary>
        /// EditMode 无 SynchronizationContext：UniTask/Task 续体落线程池必败（NUnit 报 non-void return value 或主线程违例）。
        /// 统一经 <c>[UnityTest]</c> 协程泵 <c>UniTask.ToCoroutine</c> 执行 async 主体；断言异常原样上抛。
        /// </summary>
        private static IEnumerator WaitForTask(Func<UniTask> body) => UniTask.ToCoroutine(async () => await body());

        #region 键规范化 [KEY NORMALIZATION]
        #endregion

        #region 写双发与回传 [DUAL WRITE / BACKFILL]

        [UnityTest]
        public IEnumerator WriteAtomicAsync_Online_DualWrites() => WaitForTask(async () =>
        {
            await _backend.WriteAtomicAsync(PathFor("slot1"), s_LocalBytes, CancellationToken.None);

            Assert.IsTrue(File.Exists(PathFor("slot1")));
            Assert.IsTrue(_remote.Entries.ContainsKey(KeyFor("slot1")));
            CollectionAssert.AreEqual(s_LocalBytes, _remote.Entries[KeyFor("slot1")].Bytes);
            Assert.AreEqual(0, _backend.PendingUploadCount);
        });

        [UnityTest]
        public IEnumerator WriteAtomicAsync_Offline_CommitsLocalAndBackfillsOnRecovery() => WaitForTask(async () =>
        {
            _remote.Offline = true;
            ExpectWarningLogForUtf();
            await _backend.WriteAtomicAsync(PathFor("slot1"), s_LocalBytes, CancellationToken.None);

            Assert.IsTrue(File.Exists(PathFor("slot1")));
            Assert.IsFalse(_remote.Entries.ContainsKey(KeyFor("slot1")));
            Assert.AreEqual(1, _backend.PendingUploadCount);
            Assert.IsTrue(_capturedLogs.Exists(entry => entry.Level == ELogLevel.Warning));

            _remote.Offline = false;
            // 任意一次远端可达操作触发回传重放（读路径远端缺失 → 上传 + 重放待传集合）
            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            CollectionAssert.AreEqual(s_LocalBytes, read);
            Assert.IsTrue(_remote.Entries.ContainsKey(KeyFor("slot1")));
            Assert.AreEqual(0, _backend.PendingUploadCount);
        });
        #endregion

        #region 读策略裁决 [READ ARBITRATION]
        [UnityTest]
        public IEnumerator ReadAllBytesAsync_LocalWins_IgnoresNewerRemote() => WaitForTask(async () =>
        {
            _backend.Policy = ESaveSyncPolicy.LocalWins;
            WriteMirror("slot1", s_LocalBytes, s_TimeOld);
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeNew);

            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            CollectionAssert.AreEqual(s_LocalBytes, read);
            CollectionAssert.AreEqual(s_LocalBytes, File.ReadAllBytes(PathFor("slot1")));
        });

        [UnityTest]
        public IEnumerator ReadAllBytesAsync_CloudWins_ReturnsRemoteAndRefreshesMirror() => WaitForTask(async () =>
        {
            _backend.Policy = ESaveSyncPolicy.CloudWins;
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeOld);

            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            CollectionAssert.AreEqual(s_RemoteBytes, read);
            CollectionAssert.AreEqual(s_RemoteBytes, File.ReadAllBytes(PathFor("slot1")));
        });
        [UnityTest]
        public IEnumerator ReadAllBytesAsync_Custom_ResolverDecides() => WaitForTask(async () =>
        {
            _backend.Policy = ESaveSyncPolicy.Custom;
            var resolver = new FixedResolver { Decision = ESaveSyncDecision.UseRemote };
            _backend.ConflictResolver = resolver;
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeOld);

            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            CollectionAssert.AreEqual(s_RemoteBytes, read);

            resolver.Decision = ESaveSyncDecision.UseLocal;
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            CollectionAssert.AreEqual(s_LocalBytes, read);
        });
        #endregion

        #region 枚举与同步原语 [ENUMERATION / SYNC PRIMITIVES]
        #endregion

        #region 版本通道裁决（去时钟化） [VERSION-CHANNEL RESOLUTION]

        [UnityTest]
        public IEnumerator ReadAllBytesAsync_Latest_RemoteNewerByVersion_Downloads_DespiteLocalClockAhead() => WaitForTask(async () =>
        {
            // 远端 v5（旧远端时间戳）；镜像时间戳被前拨（客户端时钟超前）——时间戳裁决会误判本地新，版本通道必须纠正
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeOld, version: 5L);
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            WriteMirrorVersionSidecar("slot1", 4L);

            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);

            CollectionAssert.AreEqual(s_RemoteBytes, read, "远端 v5 > 镜像已同步 v4 → 下载（客户端时钟偏移不参与裁决）");
            Assert.AreEqual(5L, ReadMirrorVersionSidecar(PathFor("slot1")), "下载后镜像版本推进到 v5");
        });
        #endregion

        #region 前缀下推与回传冷却 [PREFIX PUSH-DOWN / UPLOAD COOLDOWN]
        #endregion

        #region 待同步登记 [PENDING INTENT REGISTRATION]

        [Test]
        public void SyncPrimitives_WriteAtomic_RegistersUploadIntentWithoutTouchingRemote()
        {
            int raised = 0;
            _backend.PendingSyncChanged += () => raised++;

            _backend.WriteAtomic(PathFor("slot1"), s_LocalBytes, CancellationToken.None);

            Assert.IsTrue(_backend.HasPendingSync, "同步写后应存在待回传意图");
            Assert.AreEqual(1, _backend.PendingUploadCount);
            Assert.AreEqual(1, raised, "新登记应触发一次待同步回调");
            Assert.AreEqual(0, _remote.WriteCallCount, "同步原语只登记意图，不得触远端");
        }
        [UnityTest]
        public IEnumerator SynchronizeAsync_ReplaysRegisteredIntentsAndDrains() => WaitForTask(async () =>
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _remote.Seed(KeyFor("stale"), s_RemoteBytes, s_TimeNew);

            _backend.WriteAtomic(PathFor("slot1"), s_LocalBytes, CancellationToken.None);
            _backend.DeleteFile(PathFor("slot1") + ".ghost");
            _backend.DeleteDirectory(_directoryPath);

            Assert.IsTrue(_backend.HasPendingSync, "登记后应有待同步变更");

            await _backend.SynchronizeAsync(CancellationToken.None);

            Assert.AreEqual(0, _remote.Entries.Count, "前缀删除应清空目录命名空间（含既有 stale 键）；上传意图因镜像已被目录删除而自然丢弃");
            Assert.IsFalse(_backend.HasPendingSync, "回放成功后应排空");
            Assert.AreEqual(0, _backend.PendingUploadCount);
            Assert.AreEqual(0, _backend.PendingDeleteCount);
        });
        #endregion

        #region 待同步日志 [PENDING JOURNAL]

        /// <summary>数据根目录（<c>&lt;临时根&gt;/Data</c>；日志与数据同根）。</summary>
        private string DataRootPath => Path.Combine(_rootPath, SaveServiceDefaults.DATA_FOLDER_NAME);


        [Test]
        public void Journal_RoundTripAfterRecoverInterruptedWrites_RestoresIntents()
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _backend.WriteAtomic(PathFor("slot1"), s_LocalBytes, CancellationToken.None);
            _backend.DeleteFile(PathFor("slot2"));
            _backend.DeleteDirectory(Path.Combine(DataRootPath, "Folder"));

            var reloaded = new CloudSaveStorageBackend { RemoteStore = _remote, Policy = ESaveSyncPolicy.Latest };
            reloaded.RecoverInterruptedWrites(DataRootPath);

            Assert.AreEqual(1, reloaded.PendingUploadCount, "上传意图复原（键 → 数据根反推本地路径）");
            Assert.AreEqual(2, reloaded.PendingDeleteCount, "待删单键与前缀复原");
            Assert.IsTrue(reloaded.HasPendingSync);
        }
        #endregion
    }
}
