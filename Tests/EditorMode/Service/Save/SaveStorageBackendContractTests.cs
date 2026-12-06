using System.Collections.Generic;
using System.IO;
using System.Threading;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 存储后端契约套件（方案 W8.1）：以 <see cref="BackendContractScanner"/> 遍历框架内全部 <see cref="SaveStorageBackend"/> 派生，逐实现跑同一组核心契约。
    /// </summary>
    /// <remarks>
    /// 核心契约 = 原子写往返 / 覆盖写 / 删除幂等 / 写时查询 / 备份往返 / 能力位自洽； <br />
    /// 平台细则（回退替换三步、流式补丁、门串行等）由既有专项测试覆盖（FileSaveStorageBackendTests/SaveV3HardeningTests），契约套件不重复钉。 <br />
    /// 新存储后端接入：派生 <see cref="SaveStorageBackend"/> 落在 <c>Moirai.</c> 命名空间即被扫描收入。
    /// </remarks>
    public class SaveStorageBackendContractTests
    {
        private string _rootPath;

        [SetUp]
        public void SetUp()
        {
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-storage-contract-" + System.Guid.NewGuid().ToString("N"));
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
                // 临时目录删除失败不影响判定；Windows 句柄释放滞后留给系统清理
            }
        }

        private static IEnumerable<TestCaseData> BackendCases()
        {
            foreach (SaveStorageBackend backend in BackendContractScanner.ScanStorageBackends())
            {
                yield return new TestCaseData(backend).SetName($"StorageBackendContract_{backend.GetType().Name}");
            }
        }

        private string PathOf(string fileName) => Path.Combine(_rootPath, fileName);

        [Test, TestCaseSource(nameof(BackendCases))]
        public void 写原子_读回_内容一致(SaveStorageBackend backend)
        {
            string path = PathOf("contract.bin");
            byte[] payload = { 1, 2, 3, 0x7F, 0x80, 255 };

            backend.WriteAtomic(path, payload, CancellationToken.None);

            Assert.IsTrue(backend.Exists(path), "写后必须存在");
            SaveError error = backend.TryReadAllBytes(path, out byte[] bytes);
            Assert.AreEqual(SaveError.None, error, "读回不得报错");
            CollectionAssert.AreEqual(payload, bytes, "原子写后读回内容一致");
        }

        [Test, TestCaseSource(nameof(BackendCases))]
        public void 写原子_覆盖既有目标_新内容生效(SaveStorageBackend backend)
        {
            string path = PathOf("contract-overwrite.bin");
            backend.WriteAtomic(path, new byte[] { 1, 1, 1, 1 }, CancellationToken.None);
            backend.WriteAtomic(path, new byte[] { 9, 9 }, CancellationToken.None);

            backend.TryReadAllBytes(path, out byte[] bytes);
            CollectionAssert.AreEqual(new byte[] { 9, 9 }, bytes, "覆盖写后新内容生效");
        }

        [Test, TestCaseSource(nameof(BackendCases))]
        public void 删除文件_幂等_目标不存在也不抛(SaveStorageBackend backend)
        {
            string path = PathOf("contract-delete.bin");
            backend.WriteAtomic(path, new byte[] { 1 }, CancellationToken.None);

            backend.DeleteFile(path);
            backend.DeleteFile(path);

            Assert.IsFalse(backend.Exists(path), "删除后不存在");
        }

        [Test, TestCaseSource(nameof(BackendCases))]
        public void 写时查询_存在返回真_缺失返回假(SaveStorageBackend backend)
        {
            string path = PathOf("contract-time.bin");
            backend.WriteAtomic(path, new byte[] { 1 }, CancellationToken.None);

            bool found = backend.TryGetWriteTimeUtc(path, out System.DateTime writeTimeUtc);
            Assert.IsTrue(found, "已存在档必须能查到写入时间");
            Assert.Greater(writeTimeUtc, System.DateTime.MinValue);

            Assert.IsFalse(backend.TryGetWriteTimeUtc(PathOf("contract-missing.bin"), out _), "缺失档查询返回 false");
        }

        [Test, TestCaseSource(nameof(BackendCases))]
        public void 备份往返_创建后恢复_内容一致(SaveStorageBackend backend)
        {
            string path = PathOf("contract-backup.bin");
            byte[] payload = { 4, 5, 6 };
            backend.WriteAtomic(path, payload, CancellationToken.None);

            backend.CreateBackup(path);
            backend.DeleteFile(path);
            backend.RestoreBackup(path);

            SaveError error = backend.TryReadAllBytes(path, out byte[] bytes);
            Assert.AreEqual(SaveError.None, error, "恢复后读回不得报错");
            CollectionAssert.AreEqual(payload, bytes, "备份恢复后内容一致");
        }

        [Test, TestCaseSource(nameof(BackendCases))]
        public void 能力位_自洽声明(SaveStorageBackend backend)
        {
            SaveStorageCapabilities capabilities = backend.Capabilities;

            // 推荐上限必须为正数或显式 -1（不设限），0 是非法哨兵；幂等声明必须与能力位同在契约面
            Assert.IsTrue(capabilities.MaxRecommendedSize > 0 || capabilities.MaxRecommendedSize == -1,
                "推荐上限语义自洽（正数或显式 -1）");
            Assert.DoesNotThrow(() => _ = backend.IsWriteIdempotent, "幂等声明必须可读（未声明语义见 IoResilience.md）");
        }

        [Test, TestCaseSource(nameof(BackendCases))]
        public void 待同步成员_默认空操作_状态恒假(SaveStorageBackend backend)
        {
            // 待同步状态是云镜像类后端的可选增强：基类默认无待回传语义（本地文件后端恒假、回放为空操作）
            Assert.IsFalse(backend.HasPendingSync, "基类默认无待同步状态");
            Assert.DoesNotThrow(() => backend.SynchronizeAsync(CancellationToken.None), "基类默认回放为空操作");
            Assert.IsFalse(backend.HasPendingSync, "空操作后仍无待同步状态");
        }
    }
}
