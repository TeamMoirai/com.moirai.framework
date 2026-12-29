using System;
using System.IO;
using System.Threading;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// <see cref="FileSaveStorageBackend"/> 存储层契约测试：原子写入与往返、删除幂等（连带清中转日志）、槽位枚举（扩展名精确过滤 + 倒序）、单档备份/恢复、回退替换与中断恢复、能力自描述与设置默认值。
    /// </summary>
    /// <remarks>
    /// 全流程真实文件 IO（临时目录隔离）；存储层为无状态纯 .NET 实现，直接实例化测试。
    /// </remarks>
    public class FileSaveStorageBackendTests
    {
        private FileSaveStorageBackend _backend;
        private string _rootPath;

        [SetUp]
        public void SetUp()
        {
            _backend = new FileSaveStorageBackend();
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-storage-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_rootPath);
        }

        [TearDown]
        public void TearDown()
        {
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

        /// <summary>
        /// 在测试根目录下拼装目标文件路径。
        /// </summary>
        private string FilePath(string name)
        {
            return Path.Combine(_rootPath, name);
        }

        // 回退/恢复用例的三种内容，彼此可区分：旧存档、新存档、项目侧单槽备份
        private static readonly byte[] s_OldBytes = { 0x4F, 0x4C, 0x44, 0x01 };
        private static readonly byte[] s_NewBytes = { 0x4E, 0x45, 0x57, 0x02 };

        #region 原子写与读取 [WRITE / READ]

        [Test]
        public void WriteAtomic_ThenTryRead_RoundTrips()
        {
            string filePath = FilePath("slot.sav");
            byte[] bytes = { 0x4D, 0x52, 0x53, 0x41, 0x01, 0x02, 0x03 };

            _backend.WriteAtomic(filePath, bytes, CancellationToken.None);

            SaveError error = _backend.TryReadAllBytes(filePath, out byte[] loaded);
            Assert.AreEqual(SaveError.None, error);
            Assert.AreEqual(bytes, loaded, "写入字节应原样读回");
        }
        [Test]
        public void TryOpenRead_RoundTrips_AndMissingReturnsFileNotFound()
        {
            string filePath = FilePath("slot-open.sav");
            byte[] bytes = { 0x01, 0x02, 0x03, 0x04 };
            _backend.WriteAtomic(filePath, bytes, CancellationToken.None);

            SaveError error = _backend.TryOpenRead(filePath, out Stream stream);
            Assert.AreEqual(SaveError.None, error);
            Assert.IsNotNull(stream);
            using (stream)
            {
                var loaded = new byte[bytes.Length];
                int readTotal = 0;
                while (readTotal < loaded.Length)
                {
                    int read = stream.Read(loaded, readTotal, loaded.Length - readTotal);
                    if (read == 0)
                    {
                        break;
                    }

                    readTotal += read;
                }

                Assert.AreEqual(bytes.Length, readTotal, "流式读应返回全部字节");
                Assert.AreEqual(bytes, loaded);
            }

            SaveError missingError = _backend.TryOpenRead(FilePath("missing.sav"), out Stream missingStream);
            Assert.AreEqual(SaveError.FileNotFound, missingError, "缺档应判别为 FileNotFound");
            Assert.IsNull(missingStream);
        }
        #endregion

        #region 删除 [DELETE]
        #endregion

        #region 枚举 [LISTING]

        [Test]
        public void EnumerateFiles_FiltersExactExtension_NewestFirst()
        {
            // Windows GetFiles 的 8.3 通配符怪癖：*.sav 会命中 *.saveall——必须按扩展名精确过滤
            string oldFile = FilePath("slot_old.sav");
            string newFile = FilePath("slot_new.sav");
            _backend.WriteAtomic(oldFile, new byte[] { 0x01 }, CancellationToken.None);
            _backend.WriteAtomic(newFile, new byte[] { 0x02 }, CancellationToken.None);
            File.WriteAllText(FilePath("decoy.saveall"), "x");

            File.SetLastWriteTimeUtc(oldFile, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(newFile, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));

            SaveFileInfo[] files = _backend.EnumerateFiles(_rootPath, ".sav");
            Assert.AreEqual(2, files.Length, "同前缀不同扩展名的文件不应计入");
            Assert.AreEqual("slot_new", files[0].FileName, "应按最后写入时间倒序（最近优先）");
            Assert.AreEqual("slot_old", files[1].FileName);
            Assert.AreEqual(1L, files[1].SizeBytes, "元数据应携带文件大小");
            Assert.AreEqual(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), files[0].LastWriteTimeUtc);
        }
        #endregion

        #region 备份与恢复 [BACKUP / RESTORE]

        [Test]
        public void CreateBackup_ThenRestoreBackup_RoundTrips()
        {
            string filePath = FilePath("slot.sav");
            _backend.WriteAtomic(filePath, new byte[] { 0x01, 0x02 }, CancellationToken.None);

            _backend.CreateBackup(filePath);
            Assert.IsTrue(File.Exists(filePath + ".bak"), "备份应落盘");

            _backend.WriteAtomic(filePath, new byte[] { 0x09 }, CancellationToken.None);
            _backend.RestoreBackup(filePath);

            SaveError error = _backend.TryReadAllBytes(filePath, out byte[] restored);
            Assert.AreEqual(SaveError.None, error);
            Assert.AreEqual(new byte[] { 0x01, 0x02 }, restored, "恢复后应回到备份时点字节");
        }
        #endregion

        #region 回退替换与中断恢复 [FALLBACK / RECOVERY]

        [Test]
        public void FallbackReplace_ExistingTarget_ReplacesInPlaceAndLeavesNoJournal()
        {
            string filePath = FilePath("fallback-ok.sav");
            string tempPath = filePath + FileSaveStorageBackend.TEMP_FILE_SUFFIX + "t1";
            File.WriteAllBytes(filePath, s_OldBytes);
            File.WriteAllBytes(tempPath, s_NewBytes);

            FileSaveStorageBackend.FallbackReplace(tempPath, filePath);

            CollectionAssert.AreEqual(s_NewBytes, File.ReadAllBytes(filePath), "新内容必须到位");
            Assert.IsFalse(File.Exists(tempPath), "临时文件不得残留");
            Assert.IsFalse(File.Exists(filePath + FileSaveStorageBackend.JOURNAL_FILE_SUFFIX), "替换成功后不得残留日志文件");
        }
        [Test]
        public void RecoverInterruptedWrites_PrimaryMissingWithJournal_RestoresOldSave()
        {
            string filePath = FilePath("recover-crash.sav");
            File.WriteAllBytes(filePath + FileSaveStorageBackend.JOURNAL_FILE_SUFFIX, s_OldBytes);

            _backend.RecoverInterruptedWrites(_rootPath);

            Assert.IsTrue(File.Exists(filePath), "主档缺失而日志档在时应恢复回主档");
            CollectionAssert.AreEqual(s_OldBytes, File.ReadAllBytes(filePath), "恢复回来的必须是崩溃前的旧存档");
            Assert.IsFalse(File.Exists(filePath + FileSaveStorageBackend.JOURNAL_FILE_SUFFIX), "恢复后日志档应让位给主档");
        }
        #endregion

        #region 能力与配置 [CAPABILITIES / SETTINGS]
        #endregion
    }
}
