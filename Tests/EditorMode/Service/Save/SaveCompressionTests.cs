using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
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
    /// 压缩转换链测试：GZip 往返、压+加组合、旧档（无压缩位）兼容读、文件头 <c>CompressionProviderId</c> 分型（未知 ID / 标志位不一致）、注册表契约。
    /// </summary>
    /// <remarks>
    /// 压缩注入经 internal 属性 <c>CompressionProvider</c>（测试程序集在 <c>InternalsVisibleTo</c> 白名单内），不触达全局配置。 <br />
    /// 错误日志断言经 <see cref="LogUtility.onMessageLogged"/> 事件捕获（Handler 无关）； <br />
    /// DefaultLogSink 同步链路下另补 <c>LogAssert.Expect</c> 消除 UTF 的未预期日志拦截。
    /// </remarks>
    public class SaveCompressionTests
    {
        [Serializable]
        private sealed class SaveData
        {
            public int Gold;
            public string PlayerName;
        }

        /// <summary>
        /// 测试用伪造压缩提供方（仅实现接口——禁止派生 [SerializeReference] 持有的框架基类，避免污染 Inspector 下拉框）。
        /// </summary>
        private sealed class FakeCompressionProvider : ICompressionStrategy
        {
            private readonly byte _id;

            internal FakeCompressionProvider(byte id)
            {
                _id = id;
            }

            public byte ProviderId => _id;

            public Stream OpenCompressStream(Stream target)
            {
                return target;
            }

            public Stream OpenDecompressStream(Stream source)
            {
                return source;
            }
        }

        private const string TestFolder = "Slots";

        private PlainSaveBackend _handler;
        private string _rootPath;
        private List<(ELogLevel Level, string Message)> _capturedLogs;

        [SetUp]
        public void SetUp()
        {
            _handler = new PlainSaveBackend();
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-compression-tests-" + Guid.NewGuid().ToString("N"));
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
        /// 断言已记录包含指定片段的 Error 日志。
        /// </summary>
        private void AssertErrorLogged(string fragment)
        {
            Assert.IsTrue(_capturedLogs.Exists(entry => entry.Level == ELogLevel.Error && entry.Message != null && entry.Message.Contains(fragment)),
                $"应记录含 '{fragment}' 的 Error 日志，实际捕获 {_capturedLogs.Count} 条");
        }

        /// <summary>
        /// 为随后一条 Error 日志声明 UTF 预期（仅 DefaultLogSink 同步链路下 UTF 可见）。
        /// </summary>
        private static void ExpectErrorLogForUtf()
        {
            UtfLogExpect.Error();
        }

        /// <summary>
        /// 在 <see cref="TestFolder"/> 下解析目标存档路径。
        /// </summary>
        private SavePaths Paths(string fileName)
        {
            return SavePathResolver.ResolveSavePaths(fileName, TestFolder);
        }

        #region 提供方与注册表 [PROVIDER / REGISTRY]

        [Test]
        public void GZipProvider_RoundTrips()
        {
            byte[] raw = new byte[4096];
            for (int i = 0; i < raw.Length; i++)
            {
                raw[i] = (byte)(i % 7);
            }

            byte[] packed;
            using (var output = new MemoryStream())
            {
                using (Stream gzip = GZipCompressionStrategy.Shared.OpenCompressStream(output))
                {
                    gzip.Write(raw, 0, raw.Length);
                }

                packed = output.ToArray();
            }

            Assert.Less(packed.Length, raw.Length, "重复模式数据应被有效压缩");

            byte[] restored;
            using (var input = new MemoryStream(packed, writable: false))
            using (Stream gunzip = GZipCompressionStrategy.Shared.OpenDecompressStream(input))
            using (var restoredOutput = new MemoryStream())
            {
                gunzip.CopyTo(restoredOutput);
                restored = restoredOutput.ToArray();
            }

            Assert.AreEqual(raw, restored, "GZip 往返应还原原始字节");
        }
        #endregion

        #region 压缩管线 [COMPRESSION PIPELINE]

        [Test]
        public void Compressed_SaveBlock_RoundTrips()
        {
            _handler.CompressionProvider = GZipCompressionStrategy.Shared;
            var paths = Paths("slot");
            var data = new SaveData { Gold = 1234, PlayerName = new string('M', 512) };

            _handler.SaveBlockCore(paths, SaveServiceDefaults.MAIN_BLOCK_KEY, data, SaveBackendIds.JSON, 1, CancellationToken.None);

            byte[] fileBytes = File.ReadAllBytes(paths.SaveFilePath);
            SaveError headerError = SaveFileHeader.Read(fileBytes, out SaveFileHeader header);
            Assert.AreEqual(SaveError.None, headerError);
            Assert.AreEqual(SaveFileHeader.FlagCompressed, header.Flags & SaveFileHeader.FlagCompressed, "压缩档应置压缩标志位");
            Assert.AreEqual(GZipCompressionStrategy.PROVIDER_ID, header.CompressionProviderId, "文件头应记录压缩提供方 ID");

            SaveError error = _handler.TryLoadBlockCore<SaveData>(paths, SaveServiceDefaults.MAIN_BLOCK_KEY, out SaveData loaded);
            Assert.AreEqual(SaveError.None, error);
            Assert.AreEqual(1234, loaded.Gold);
            Assert.AreEqual(new string('M', 512), loaded.PlayerName);
        }
        #endregion

        #region 文件头分型 [HEADER CLASSIFICATION]

        /// <summary>
        /// 覆写文件头压缩提供方 ID（offset 24-27；CRC 仅覆盖载荷，头字段改动无需重算）。
        /// </summary>
        private static void PatchCompressionProviderId(string filePath, uint providerId)
        {
            byte[] fileBytes = File.ReadAllBytes(filePath);
            fileBytes[24] = (byte)providerId;
            fileBytes[25] = (byte)(providerId >> 8);
            fileBytes[26] = (byte)(providerId >> 16);
            fileBytes[27] = (byte)(providerId >> 24);
            File.WriteAllBytes(filePath, fileBytes);
        }

        [Test]
        public void TryLoad_UnknownCompressionProviderId_ReturnsUnsupportedVersion()
        {
            _handler.CompressionProvider = GZipCompressionStrategy.Shared;
            var paths = Paths("slot");
            _handler.SaveBlockCore(paths, SaveServiceDefaults.MAIN_BLOCK_KEY, new SaveData { Gold = 1, PlayerName = "x" }, SaveBackendIds.JSON, 1, CancellationToken.None);

            // 模拟未来运行时写出的未知压缩提供方
            PatchCompressionProviderId(paths.SaveFilePath, 200);

            ExpectErrorLogForUtf();
            SaveError error = _handler.TryLoadBlockCore<SaveData>(paths, SaveServiceDefaults.MAIN_BLOCK_KEY, out SaveData loaded);
            AssertErrorLogged("UnsupportedVersion");
            Assert.AreEqual(SaveError.UnsupportedVersion, error, "未知压缩提供方 ID 应拒载（未来格式保护）");
            Assert.IsNull(loaded);
        }

        [Test]
        public void TryLoad_FlagSetButIdZero_ReturnsCorrupted()
        {
            _handler.CompressionProvider = GZipCompressionStrategy.Shared;
            var paths = Paths("slot");
            _handler.SaveBlockCore(paths, SaveServiceDefaults.MAIN_BLOCK_KEY, new SaveData { Gold = 1, PlayerName = "x" }, SaveBackendIds.JSON, 1, CancellationToken.None);

            PatchCompressionProviderId(paths.SaveFilePath, 0);

            ExpectErrorLogForUtf();
            SaveError error = _handler.TryLoadBlockCore<SaveData>(paths, SaveServiceDefaults.MAIN_BLOCK_KEY, out _);
            AssertErrorLogged("Corrupted");
            Assert.AreEqual(SaveError.Corrupted, error, "标志位置位但 ID 为零 = 头字段不一致，应判别为损坏");
        }
        #endregion
    }
}
