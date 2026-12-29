using System;
using System.Collections.Generic;
using System.IO;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using static Moirai.Atropos.LogSink;

namespace Service.Save
{
    /// <summary>
    /// 存档回归语料加载：入库的历史样本必须按既有契约读回或明确拒载。
    /// </summary>
    /// <remarks>
    /// 语料由 <see cref="SaveCorpusGeneratorTests"/> 在基线提交写出，此后只读；任何一项变红都说明线格式或读路径发生了未声明的变化。 <br />
    /// 错误日志经 <see cref="LogUtility.onMessageLogged"/> 捕获断言，另补 UTF 预期消除未处理日志拦截。
    /// </remarks>
    public class SaveCorpusRegressionTests
    {
        private const string PROFILE_KEY = "profile";
        private const string OPTIONS_KEY = "options";

        private readonly List<ELogLevel> _capturedLevels = new List<ELogLevel>();

        [SetUp]
        public void SetUp()
        {
            LogUtility.onMessageLogged += CaptureLog;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= CaptureLog;
        }

        private void CaptureLog(ELogLevel level, string message, Exception exception)
        {
            _capturedLevels.Add(level);
        }

        /// <summary>
        /// Load_明文档_数据块按原值还原
        /// </summary>
        [Test]
        public void Load_PlainDocument_RestoresBlocksAsOriginal()
        {
            var handler = new PlainSaveBackend();
            SavePaths paths = RequireCorpus("plain_json.sav");

            SaveError profileError = handler.TryLoadBlockCore<SaveCorpusData.Profile>(paths, PROFILE_KEY, out SaveCorpusData.Profile profile);
            SaveError optionsError = handler.TryLoadBlockCore<SaveCorpusData.Options>(paths, OPTIONS_KEY, out SaveCorpusData.Options options);

            Assert.AreEqual(SaveError.None, profileError, "profile 块应读回");
            Assert.AreEqual(SaveError.None, optionsError, "options 块应读回");
            SaveCorpusData.AssertProfileEquals(SaveCorpusData.CreateProfile(), profile);
            Assert.AreEqual(SaveCorpusData.CreateOptions().Language, options.Language);
        }

        /// <summary>
        /// Load_加密压缩档_数据块按原值还原
        /// </summary>
        [Test]
        public void Load_EncryptedCompressed_RestoresBlocksAsOriginal()
        {
            SavePaths paths = RequireCorpus("aes_gzip_json.sav");
            var handler = CreateEncryptedHandler(isCompressed: true);

            SaveError profileError = handler.TryLoadBlockCore<SaveCorpusData.Profile>(paths, PROFILE_KEY, out SaveCorpusData.Profile profile);
            SaveError optionsError = handler.TryLoadBlockCore<SaveCorpusData.Options>(paths, OPTIONS_KEY, out SaveCorpusData.Options options);

            Assert.AreEqual(SaveError.None, profileError, "加密压缩档的 profile 块应读回");
            Assert.AreEqual(SaveError.None, optionsError, "加密压缩档的 options 块应读回");
            SaveCorpusData.AssertProfileEquals(SaveCorpusData.CreateProfile(), profile);
            Assert.AreEqual(SaveCorpusData.CreateOptions().Volume, options.Volume);
        }
        /// <summary>
        /// Load_截断头_判无效格式
        /// </summary>
        [Test]
        public void Load_TruncatedHeader_ReturnsInvalidFormat()
        {
            UtfLogExpect.Error();
            SaveError error = new PlainSaveBackend().TryLoadBlockCore<SaveCorpusData.Profile>(RequireCorpus("truncated_header.sav"), PROFILE_KEY, out SaveCorpusData.Profile profile);

            Assert.AreEqual(SaveError.InvalidFormat, error, "不足一个文件头的样本应判无效格式");
            Assert.IsNull(profile);
            AssertErrorLogged();
        }
        /// <summary>
        /// Load_未知后端块_判无效格式
        /// </summary>
        [Test]
        public void Load_UnknownBackendBlock_ReturnsInvalidFormat()
        {
            UtfLogExpect.Error();
            SaveError error = new PlainSaveBackend().TryLoadBlockCore<SaveCorpusData.Profile>(RequireCorpus("unknown_backend_id.sav"), PROFILE_KEY, out SaveCorpusData.Profile profile);

            Assert.AreEqual(SaveError.InvalidFormat, error, "后端不在册的块应明确拒绝，不得静默按别的后端解析");
            Assert.IsNull(profile);
            AssertErrorLogged();
        }
        private static SavePaths RequireCorpus(string fileName)
        {
            string path = SaveCorpusData.CorpusPath(fileName);
            Assert.IsTrue(File.Exists(path), $"存档回归语料缺失：{path}（语料只读，缺失时不要重建，先查线格式是否变化）");
            return new SavePaths(Path.GetDirectoryName(path), path, Path.GetFileNameWithoutExtension(path), "Corpus");
        }

        private static AESEncryptedSaveBackend CreateEncryptedHandler(bool isCompressed)
        {
            var provider = new StaticKeyDerivationStrategy();
            provider.SetDerivationParameters(SaveCorpusData.PASSPHRASE, SaveEncryptor.DEFAULT_SALT, SaveEncryptor.DEFAULT_ITERATIONS);
            var handler = new AESEncryptedSaveBackend { KeyProvider = provider };
            if (isCompressed)
            {
                handler.CompressionProvider = GZipCompressionStrategy.Shared;
            }

            return handler;
        }

        private void AssertErrorLogged()
        {
            Assert.IsTrue(_capturedLevels.Contains(ELogLevel.Error), "拒载须经错误日志可观测");
            _capturedLevels.Clear();
        }
    }
}
