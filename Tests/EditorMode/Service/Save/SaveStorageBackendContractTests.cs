using System.Collections.Generic;
using System.IO;
using System.Threading;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 存储后端契约套件：以 <see cref="BackendContractScanner"/> 遍历框架内全部 <see cref="SaveStorageBackend"/> 派生，逐实现跑同一组核心契约。
    /// </summary>
    /// <remarks>
    /// 核心契约 = 原子写往返 / 覆盖写 / 删除幂等 / 写时查询 / 备份往返 / 能力位自洽； <br />
    /// 平台细则（回退替换三步、流式补丁、门串行等）由既有专项测试覆盖（FileSaveStorageBackendTests/SaveHardeningTests），契约套件不重复钉。 <br />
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

        /// <summary>
        /// 写原子_读回_内容一致
        /// </summary>
        [Test, TestCaseSource(nameof(BackendCases))]
        public void WriteAtomic_ReadBack_ContentMatches(SaveStorageBackend backend)
        {
            string path = PathOf("contract.bin");
            byte[] payload = { 1, 2, 3, 0x7F, 0x80, 255 };

            backend.WriteAtomic(path, payload, CancellationToken.None);

            Assert.IsTrue(backend.Exists(path), "写后必须存在");
            SaveError error = backend.TryReadAllBytes(path, out byte[] bytes);
            Assert.AreEqual(SaveError.None, error, "读回不得报错");
            CollectionAssert.AreEqual(payload, bytes, "原子写后读回内容一致");
        }

        /// <summary>
        /// 写原子_覆盖既有目标_新内容生效
        /// </summary>
        [Test, TestCaseSource(nameof(BackendCases))]
        public void WriteAtomic_OverwriteExisting_NewContentTakesEffect(SaveStorageBackend backend)
        {
            string path = PathOf("contract-overwrite.bin");
            backend.WriteAtomic(path, new byte[] { 1, 1, 1, 1 }, CancellationToken.None);
            backend.WriteAtomic(path, new byte[] { 9, 9 }, CancellationToken.None);

            backend.TryReadAllBytes(path, out byte[] bytes);
            CollectionAssert.AreEqual(new byte[] { 9, 9 }, bytes, "覆盖写后新内容生效");
        }
    }
}
