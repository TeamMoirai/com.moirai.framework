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
using static Moirai.Atropos.LogHandler;

namespace Service.Save
{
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
        /// 内存 Fake 远端 KV（时钟偏移模拟云端权威时钟偏差；故障注入模拟离线/远端失败）。
        /// </summary>
        private sealed class FakeCloudKvStore : CloudSaveKvStore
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

        /// <summary>
        /// 捕获型裁决器（断言枚举路径传入的远端尺寸/版本——元信息无载荷，不得从 Bytes 推导为 0）。
        /// </summary>
        private sealed class CapturingResolver : SaveSyncConflictResolver
        {
            public string LastKey;
            public SaveSyncEntryInfo LastLocal;
            public SaveSyncEntryInfo LastRemote;
            public ESaveSyncDecision Decision = ESaveSyncDecision.UseLocal;

            public override ESaveSyncDecision Resolve(string key, SaveSyncEntryInfo localEntry, SaveSyncEntryInfo remoteEntry)
            {
                LastKey = key;
                LastLocal = localEntry;
                LastRemote = remoteEntry;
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
            SaveServiceHandler.s_OverrideBasePath = _rootPath;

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
            SaveServiceHandler.s_OverrideBasePath = null;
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
        /// 为随后一条 Warning 日志声明 UTF 预期（仅 DefaultLogHandler 同步链路下 UTF 可见）。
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

        [Test]
        public void ToCloudKey_DataRootedPath_ReturnsRelativeSlashKey()
        {
            string path = Path.Combine(_rootPath, "Data", "Slots", "slot1.sav");
            Assert.AreEqual("Slots/slot1.sav", CloudSaveStorageBackend.ToCloudKey(path));
        }

        [Test]
        public void ToCloudKey_NonRootedPath_NormalizesSeparators()
        {
            Assert.AreEqual("tmp/x.sav", CloudSaveStorageBackend.ToCloudKey("tmp\\x.sav"));
        }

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

        [UnityTest]
        public IEnumerator DeleteFileAsync_Offline_PendsDeleteAndReplaysOnRecovery() => WaitForTask(async () =>
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _remote.Seed(KeyFor("slot1"), s_LocalBytes, s_TimeNew);

            _remote.Offline = true;
            ExpectWarningLogForUtf();
            await _backend.DeleteFileAsync(PathFor("slot1"), CancellationToken.None);
            Assert.IsFalse(File.Exists(PathFor("slot1")));
            Assert.IsTrue(_remote.Entries.ContainsKey(KeyFor("slot1")));
            Assert.AreEqual(1, _backend.PendingDeleteCount);

            _remote.Offline = false;
            await _backend.WriteAtomicAsync(PathFor("slot2"), s_LocalBytes, CancellationToken.None);
            Assert.IsFalse(_remote.Entries.ContainsKey(KeyFor("slot1")));
            Assert.AreEqual(0, _backend.PendingDeleteCount);
        });

        #endregion

        #region 读策略裁决 [READ ARBITRATION]

        [UnityTest]
        public IEnumerator ReadAllBytesAsync_Latest_RemoteNewer_ReturnsRemoteAndRefreshesMirror() => WaitForTask(async () =>
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeOld);
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeNew);

            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            CollectionAssert.AreEqual(s_RemoteBytes, read);
            CollectionAssert.AreEqual(s_RemoteBytes, File.ReadAllBytes(PathFor("slot1")));
            Assert.AreEqual(s_TimeNew, File.GetLastWriteTimeUtc(PathFor("slot1")));
        });

        [UnityTest]
        public IEnumerator ReadAllBytesAsync_Latest_LocalNewer_KeepsLocalAndUploads() => WaitForTask(async () =>
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeOld);

            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            CollectionAssert.AreEqual(s_LocalBytes, read);
            CollectionAssert.AreEqual(s_LocalBytes, _remote.Entries[KeyFor("slot1")].Bytes);
        });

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
        public IEnumerator ReadAllBytesAsync_CloudWins_Offline_FallsBackToMirror() => WaitForTask(async () =>
        {
            _backend.Policy = ESaveSyncPolicy.CloudWins;
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeNew);
            _remote.Offline = true;

            ExpectWarningLogForUtf();
            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            CollectionAssert.AreEqual(s_LocalBytes, read);
            Assert.IsTrue(_capturedLogs.Exists(entry => entry.Level == ELogLevel.Warning));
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

        [UnityTest]
        public IEnumerator ReadAllBytesAsync_CustomWithoutResolver_FallsBackToLatestWithWarning() => WaitForTask(async () =>
        {
            _backend.Policy = ESaveSyncPolicy.Custom;
            WriteMirror("slot1", s_LocalBytes, s_TimeOld);
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeNew);

            ExpectWarningLogForUtf();
            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            CollectionAssert.AreEqual(s_RemoteBytes, read);
        });

        [UnityTest]
        public IEnumerator EnumerateFilesAsync_Custom_PassesRemoteSizeAndVersionFromListing() => WaitForTask(async () =>
        {
            // 枚举裁决：远端条目仅有元信息（无 Bytes）——SizeBytes/Version 必须原样进入裁决器
            _backend.Policy = ESaveSyncPolicy.Custom;
            var resolver = new CapturingResolver { Decision = ESaveSyncDecision.UseLocal };
            _backend.ConflictResolver = resolver;
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeNew, version: 9L);

            await _backend.EnumerateFilesAsync(_directoryPath, ".sav", CancellationToken.None);

            Assert.IsNotNull(resolver.LastKey, "双侧并集冲突应触发自定义裁决");
            Assert.AreEqual(s_RemoteBytes.LongLength, resolver.LastRemote.SizeBytes, "远端尺寸须取枚举清单 SizeBytes（不得因 Bytes 为 null 恒 0）");
            Assert.AreEqual(9L, resolver.LastRemote.Version, "远端修订号须原样传入裁决器");
            Assert.AreEqual(s_LocalBytes.LongLength, resolver.LastLocal.SizeBytes);
        });

        [UnityTest]
        public IEnumerator ReadAllBytesAsync_RemoteOnly_DownloadsToMirror() => WaitForTask(async () =>
        {
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeNew);

            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            CollectionAssert.AreEqual(s_RemoteBytes, read);
            Assert.IsTrue(File.Exists(PathFor("slot1")));
            Assert.AreEqual(s_TimeNew, File.GetLastWriteTimeUtc(PathFor("slot1")));
        });

        [UnityTest]
        public IEnumerator ReadAllBytesAsync_BothMissing_ReturnsNull() => WaitForTask(async () =>
        {
            byte[] read = await _backend.ReadAllBytesAsync(PathFor("missing"), CancellationToken.None);
            Assert.IsNull(read);
        });

        #endregion

        #region 枚举与同步原语 [ENUMERATION / SYNC PRIMITIVES]

        [UnityTest]
        public IEnumerator EnumerateFilesAsync_Latest_UnionPicksNewer() => WaitForTask(async () =>
        {
            WriteMirror("slot-local-only", s_LocalBytes, s_TimeOld);
            WriteMirror("slot-both", s_LocalBytes, s_TimeOld);
            _remote.Seed(KeyFor("slot-both"), s_RemoteBytes, s_TimeNew);
            _remote.Seed(KeyFor("slot-remote-only"), s_RemoteBytes, s_TimeNew);

            SaveFileInfo[] files = await _backend.EnumerateFilesAsync(_directoryPath, ".sav", CancellationToken.None);
            Assert.AreEqual(3, files.Length);
            // 按时间倒序：两个 New 在前（次序不定），Old 殿后
            Assert.AreEqual(s_TimeOld, files[2].LastWriteTimeUtc);
            var names = new List<string>();
            for (int i = 0; i < files.Length; i++)
            {
                names.Add(files[i].FileName);
            }

            CollectionAssert.AreEquivalent(new[] { "slot-local-only", "slot-both", "slot-remote-only" }, names);
        });

        [UnityTest]
        public IEnumerator EnumerateFilesAsync_Offline_FallsBackToMirror() => WaitForTask(async () =>
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _remote.Seed(KeyFor("slot2"), s_RemoteBytes, s_TimeNew);
            _remote.Offline = true;

            ExpectWarningLogForUtf();
            SaveFileInfo[] files = await _backend.EnumerateFilesAsync(_directoryPath, ".sav", CancellationToken.None);
            Assert.AreEqual(1, files.Length);
            Assert.AreEqual("slot1", files[0].FileName);
        });

        [Test]
        public void SyncPrimitives_OperateOnMirrorOnly()
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);

            Assert.IsTrue(_backend.Exists(PathFor("slot1")));
            Assert.AreEqual(SaveError.None, _backend.TryReadAllBytes(PathFor("slot1"), out byte[] bytes));
            CollectionAssert.AreEqual(s_LocalBytes, bytes);

            // 同步写只落镜像、不触远端
            _backend.WriteAtomic(PathFor("slot2"), s_LocalBytes, CancellationToken.None);
            Assert.IsTrue(File.Exists(PathFor("slot2")));
            Assert.IsFalse(_remote.Entries.ContainsKey(KeyFor("slot2")));
        }

        [Test]
        public void Capabilities_DeclaresMirrorSyncReads_NotAuthoritative()
        {
            SaveStorageCapabilities capabilities = _backend.Capabilities;
            Assert.IsFalse(capabilities.SyncReadsAuthoritative, "云镜像后端同步读应声明非权威（同步裸名读仅见镜像）");
            Assert.IsTrue(capabilities.SupportsTrueAsyncIO, "远端网络 IO 应声明真异步");
        }

        [Test]
        public void TryGetWriteTimeUtc_QueriesMirrorTimestamp()
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);

            bool found = _backend.TryGetWriteTimeUtc(PathFor("slot1"), out DateTime writeTimeUtc);

            Assert.IsTrue(found, "镜像存在时应查询成功");
            Assert.AreEqual(s_TimeNew, writeTimeUtc, "镜像时间应与文件系统元数据一致（非远端权威时钟）");
            Assert.IsFalse(_backend.TryGetWriteTimeUtc(PathFor("missing"), out _), "缺档应返回 false");
        }

        [Test]
        public void RecoverInterruptedWrites_RestoresMirrorJournal()
        {
            string path = PathFor("crashed");
            File.WriteAllBytes(path + FileSaveStorageBackend.JOURNAL_FILE_SUFFIX, s_LocalBytes);

            ExpectWarningLogForUtf();
            _backend.RecoverInterruptedWrites(_rootPath);

            Assert.IsTrue(File.Exists(path), "云后端必须转发镜像的中断恢复，否则非 NTFS 上的中转日志永远抬不回来");
            CollectionAssert.AreEqual(s_LocalBytes, File.ReadAllBytes(path), "恢复回来的必须是崩溃前的旧档");
            Assert.IsFalse(File.Exists(path + FileSaveStorageBackend.JOURNAL_FILE_SUFFIX), "恢复后日志档应让位给主档");
        }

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

        [UnityTest]
        public IEnumerator ReadAllBytesAsync_Latest_InSyncVersion_CleanMirror_NoTransfer() => WaitForTask(async () =>
        {
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeNew, version: 5L);
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            WriteMirrorVersionSidecar("slot1", 5L);

            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);

            CollectionAssert.AreEqual(s_LocalBytes, read, "版本相等且镜像干净 → 不下载");
            Assert.AreEqual(5L, _remote.Entries[KeyFor("slot1")].Version, "镜像干净 → 不上传（远端版本不变）");
            CollectionAssert.AreEqual(s_RemoteBytes, _remote.Entries[KeyFor("slot1")].Bytes);
        });

        [UnityTest]
        public IEnumerator ReadAllBytesAsync_Latest_InSyncVersion_DirtyMirror_Uploads() => WaitForTask(async () =>
        {
            // 干净对齐 v5 后镜像被本地改写（同步原语直通不更新 sidecar → mtime 失配 = 脏）
            byte[] newLocalBytes = { 7, 7, 7 };
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeNew, version: 5L);
            _remote.NextVersion = 5L; // 修订号发生器与已播种版本对齐（下次远端写入分配 6）
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            WriteMirrorVersionSidecar("slot1", 5L);
            string path = PathFor("slot1");
            File.WriteAllBytes(path, newLocalBytes);
            File.SetLastWriteTimeUtc(path, s_TimeNew.AddSeconds(1));

            byte[] read = await _backend.ReadAllBytesAsync(path, CancellationToken.None);

            CollectionAssert.AreEqual(newLocalBytes, read, "脏镜像为本地事实——读返回本地内容");
            CollectionAssert.AreEqual(newLocalBytes, _remote.Entries[KeyFor("slot1")].Bytes, "脏镜像应回传远端");
            Assert.AreEqual(6L, _remote.Entries[KeyFor("slot1")].Version, "远端分配新修订号");
            Assert.AreEqual(6L, ReadMirrorVersionSidecar(path), "上传后镜像版本推进");
        });

        [UnityTest]
        public IEnumerator ReadAllBytesAsync_Latest_NoVersionChannel_FallsBackToTimestamp() => WaitForTask(async () =>
        {
            // 远端不提供版本号（0）——回退时间戳裁决（远端时间戳新者优先）
            _remote.Seed(KeyFor("slot1"), s_RemoteBytes, s_TimeNew);
            WriteMirror("slot1", s_LocalBytes, s_TimeOld);

            byte[] read = await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);

            CollectionAssert.AreEqual(s_RemoteBytes, read, "无版本通道时保持时间戳裁决语义");
            Assert.AreEqual(0L, ReadMirrorVersionSidecar(PathFor("slot1")), "无版本后端不产生 sidecar");
        });

        #endregion

        #region 前缀下推与回传冷却 [PREFIX PUSH-DOWN / UPLOAD COOLDOWN]

        [UnityTest]
        public IEnumerator EnumerateFilesAsync_PassesDirectoryPrefixToStore() => WaitForTask(async () =>
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _remote.Seed(KeyFor("slot2"), s_RemoteBytes, s_TimeNew);

            await _backend.EnumerateFilesAsync(_directoryPath, ".sav", CancellationToken.None);

            Assert.AreEqual(TestFolder + "/", _remote.LastEnumeratePrefix, "枚举必须下推目录前缀（服务端过滤接入点）");
        });

        [UnityTest]
        public IEnumerator ReadAllBytesAsync_MirrorOnly_FailingUpload_CooldownSuppressesRetryStorm() => WaitForTask(async () =>
        {
            // 镜像独有 + 远端读可达但写持续失败：冷却期内读不再额外触发镜像独有补传
            // （每次读仍各有一次 backfill 重放尝试——重放是独立机制，冷却只抑制读触发的补传）
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _remote.WritesOffline = true;

            ExpectWarningLogForUtf();
            await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            int afterFirstRead = _remote.WriteCallCount;
            Assert.AreEqual(1, afterFirstRead, "首次读经镜像独有分支触发一次补传尝试");
            Assert.AreEqual(1, _backend.PendingUploadCount);

            // 冷却期内（默认 30s）：读只经 backfill 重放尝试一次，镜像独有补传被抑制
            await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            int afterSecondRead = _remote.WriteCallCount;
            Assert.AreEqual(afterFirstRead + 1, afterSecondRead, "冷却期内读不再额外触发镜像独有补传（仅重放一次）");

            // 冷却过期：读恢复「重放 + 镜像独有补传」两次尝试
            _backend.UploadRetryCooldown = TimeSpan.Zero;
            await _backend.ReadAllBytesAsync(PathFor("slot1"), CancellationToken.None);
            Assert.AreEqual(afterSecondRead + 2, _remote.WriteCallCount, "冷却过期后恢复镜像独有补传尝试");
        });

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

        [Test]
        public void SyncPrimitives_WriteAtomic_SameKeyCoalescesToOneIntent()
        {
            int raised = 0;
            _backend.PendingSyncChanged += () => raised++;

            _backend.WriteAtomic(PathFor("slot1"), s_LocalBytes, CancellationToken.None);
            _backend.WriteAtomic(PathFor("slot1"), s_RemoteBytes, CancellationToken.None);
            _backend.WriteAtomic(PathFor("slot1"), s_LocalBytes, CancellationToken.None);

            Assert.AreEqual(1, _backend.PendingUploadCount, "同键重复写合并为一条待回传意图（重放推送镜像当前内容）");
            Assert.AreEqual(1, raised, "合并不重复触发回调");
        }

        [Test]
        public void SyncPrimitives_WriteAtomic_CorruptSidecar_NotRegistered()
        {
            _backend.WriteAtomic(PathFor("slot1") + SaveServiceHandler.CorruptFileSuffix, s_LocalBytes, CancellationToken.None);

            Assert.IsFalse(_backend.HasPendingSync, "本地隔离诊断 sidecar 不入云");
            Assert.AreEqual(0, _backend.PendingUploadCount);
        }

        [Test]
        public void SyncPrimitives_DeleteFile_RegistersDeleteIntent()
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _remote.Seed(KeyFor("slot1"), s_LocalBytes, s_TimeNew);

            _backend.DeleteFile(PathFor("slot1"));

            Assert.AreEqual(1, _backend.PendingDeleteCount, "同步删除应登记待删意图");
            Assert.AreEqual(1, _remote.Entries.Count, "同步删除只登记意图，远端暂不动");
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

        [UnityTest]
        public IEnumerator SynchronizeAsync_RemoteOffline_KeepsPendingRecordsWithoutThrowing() => WaitForTask(async () =>
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _backend.WriteAtomic(PathFor("slot1"), s_LocalBytes, CancellationToken.None);
            _remote.Offline = true;

            ExpectWarningLogForUtf();
            await _backend.SynchronizeAsync(CancellationToken.None);

            Assert.AreEqual(1, _backend.PendingUploadCount, "远端失败保留待同步记录（重试节奏由触发方决定）");
            Assert.IsTrue(_backend.HasPendingSync);
        });

        [Test]
        public void SynchronizeAsync_WithoutRemoteStore_CompletesWithoutPending()
        {
            var backend = new CloudSaveStorageBackend { RemoteStore = null, Policy = ESaveSyncPolicy.Latest };

            // 无远端（纯本地镜像）：同步原语不登记、回放为空操作——待同步状态恒假
            backend.WriteAtomic(Path.Combine(_directoryPath, "local-only.sav"), s_LocalBytes, CancellationToken.None);

            Assert.IsFalse(backend.HasPendingSync);
        }

        #endregion

        #region 待同步日志 [PENDING JOURNAL]

        /// <summary>数据根目录（<c>&lt;临时根&gt;/Data</c>；日志与数据同根）。</summary>
        private string DataRootPath => Path.Combine(_rootPath, SaveServiceDefaults.DATA_FOLDER_NAME);

        /// <summary>待同步日志完整路径。</summary>
        private string JournalPath => CloudSyncPendingJournal.ResolvePath(DataRootPath);

        [Test]
        public void SyncPrimitives_WriteAtomic_IntentJournalizedBeforeMirrorCommit()
        {
            _backend.WriteAtomic(PathFor("slot1"), s_LocalBytes, CancellationToken.None);

            Assert.IsTrue(File.Exists(JournalPath), "登记即落盘（意图先于数据）");
            string[] lines = File.ReadAllLines(JournalPath);
            Assert.AreEqual(1, lines.Length);
            Assert.AreEqual("U\t" + KeyFor("slot1"), lines[0]);
        }

        [Test]
        public void Journal_SameKeyWrites_SingleLine()
        {
            _backend.WriteAtomic(PathFor("slot1"), s_LocalBytes, CancellationToken.None);
            _backend.WriteAtomic(PathFor("slot1"), s_RemoteBytes, CancellationToken.None);

            Assert.AreEqual(1, File.ReadAllLines(JournalPath).Length, "同键合并在日志层面同样只记一条");
        }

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

        [Test]
        public void Journal_TornLastLine_DroppedWithWarning()
        {
            // 完整行必以换行收尾；末行无换行 = 上次进程追加中途被截断
            File.WriteAllText(JournalPath, "U\t" + KeyFor("slot1") + "\nU\t" + KeyFor("torn"), new UTF8Encoding(false));

            var reloaded = new CloudSaveStorageBackend { RemoteStore = _remote, Policy = ESaveSyncPolicy.Latest };
            ExpectWarningLogForUtf();
            reloaded.RecoverInterruptedWrites(DataRootPath);

            Assert.AreEqual(1, reloaded.PendingUploadCount, "撕裂末行丢弃，完整行保留");
            Assert.IsTrue(_capturedLogs.Exists(entry => entry.Level == ELogLevel.Warning));
        }

        [UnityTest]
        public IEnumerator Journal_RewrittenAfterReplayRemovesSucceededIntents() => WaitForTask(async () =>
        {
            WriteMirror("slot1", s_LocalBytes, s_TimeNew);
            _backend.WriteAtomic(PathFor("slot1"), s_LocalBytes, CancellationToken.None);

            _remote.Offline = true;
            ExpectWarningLogForUtf();
            await _backend.SynchronizeAsync(CancellationToken.None);
            Assert.AreEqual(1, File.ReadAllLines(JournalPath).Length, "回放失败不重写（记录保留）");

            _remote.Offline = false;
            await _backend.SynchronizeAsync(CancellationToken.None);
            Assert.AreEqual(0, _backend.PendingUploadCount);
            Assert.AreEqual(0, File.ReadAllLines(JournalPath).Length, "全部回放成功后日志整写清空");
        });

        #endregion
    }
}
