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
    /// 密钥提供方测试：静态密钥（新语义等价）、口令注入、HKDF 按用户派生，以及加密处理器经 <see cref="IKeyDerivationStrategy"/> 密钥来源的全链路往返。
    /// </summary>
    /// <remarks>
    /// 处理器密钥提供方注入经 internal 属性 <c>KeyProvider</c>（测试程序集在 <c>InternalsVisibleTo</c> 白名单内）； <br />
    /// 测试不提供方派生 <c>[SerializeReference]</c> 持有的框架基类（避免污染 Inspector 下拉框）——全部使用框架内置实现。 <br />
    /// 错误日志断言经 <see cref="LogUtility.onMessageLogged"/> 事件捕获（Handler 无关）； <br />
    /// DefaultLogSink 同步链路下另补 <c>LogAssert.Expect</c> 消除 UTF 的未预期日志拦截。
    /// </remarks>
    public class KeyDerivationStrategyTests
    {
        [Serializable]
        private sealed class SaveData
        {
            public int Gold;
            public string PlayerName;
        }

        private string _rootPath;
        private string _directoryPath;
        private SavePaths _paths;
        private List<(ELogLevel Level, string Message)> _capturedLogs;

        [SetUp]
        public void SetUp()
        {
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-key-tests-" + Guid.NewGuid().ToString("N"));
            _directoryPath = Path.Combine(_rootPath, SaveServiceDefaults.DATA_FOLDER_NAME, "Slots");
            Directory.CreateDirectory(_directoryPath);
            SaveBackend.s_OverrideBasePath = _rootPath;
            _paths = new SavePaths(_directoryPath, Path.Combine(_directoryPath, "slot.sav"));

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

        #region 静态密钥 [STATIC KEY]
        #endregion

        #region 口令注入 [PASSPHRASE]
        [Test]
        public void Passphrase_SetThenClear_Transitions()
        {
            var provider = new PassphraseKeyDerivationStrategy();
            provider.SetPassphrase("player-password");
            Assert.IsTrue(provider.HasPassphrase);

            SaveError error = provider.TryGetKeyMaterial(out byte[] encKey, out _);
            Assert.AreEqual(SaveError.None, error);
            Assert.IsNotNull(encKey);

            provider.ClearPassphrase();
            Assert.IsFalse(provider.HasPassphrase);
            Assert.AreEqual(SaveError.InvalidArgument, provider.TryGetKeyMaterial(out _, out _), "清除口令后应回到未注入分型");
        }

        [Test]
        public void Passphrase_HandlerRoundTrip()
        {
            var writerProvider = new PassphraseKeyDerivationStrategy();
            writerProvider.SetPassphrase("player-password");
            var writer = new AESEncryptedSaveBackend { KeyProvider = writerProvider };
            writer.SaveBlockCore(_paths, SaveServiceDefaults.MAIN_BLOCK_KEY, new SaveData { Gold = 66, PlayerName = "locked" }, SaveBackendIds.JSON, 1, CancellationToken.None);

            var readerProvider = new PassphraseKeyDerivationStrategy();
            readerProvider.SetPassphrase("player-password");
            var reader = new AESEncryptedSaveBackend { KeyProvider = readerProvider };

            SaveError error = reader.TryLoadBlockCore<SaveData>(_paths, SaveServiceDefaults.MAIN_BLOCK_KEY, out SaveData loaded);
            Assert.AreEqual(SaveError.None, error);
            Assert.AreEqual(66, loaded.Gold);
        }
        #endregion

        #region HKDF 按用户派生 [HKDF PER-USER]
        [Test]
        public void Hkdf_HandlerIsolation_PerUser()
        {
            var writer = new AESEncryptedSaveBackend
            {
                KeyProvider = new HKDFPerUserKeyDerivationStrategy { UserId = "user-a" }
            };
            writer.SaveBlockCore(_paths, SaveServiceDefaults.MAIN_BLOCK_KEY, new SaveData { Gold = 42, PlayerName = "user-a-data" }, SaveBackendIds.JSON, 1, CancellationToken.None);

            var wrongUser = new AESEncryptedSaveBackend
            {
                KeyProvider = new HKDFPerUserKeyDerivationStrategy { UserId = "user-b" }
            };

            ExpectErrorLogForUtf();
            SaveError wrongError = wrongUser.TryLoadBlockCore<SaveData>(_paths, SaveServiceDefaults.MAIN_BLOCK_KEY, out SaveData rejected);
            AssertErrorLogged("IntegrityCheckFailed");
            Assert.AreEqual(SaveError.IntegrityCheckFailed, wrongError, "他用户密钥应在 HMAC 层被拦截");
            Assert.IsNull(rejected);

            var sameUser = new AESEncryptedSaveBackend
            {
                KeyProvider = new HKDFPerUserKeyDerivationStrategy { UserId = "user-a" }
            };
            SaveError error = sameUser.TryLoadBlockCore<SaveData>(_paths, SaveServiceDefaults.MAIN_BLOCK_KEY, out SaveData loaded);
            Assert.AreEqual(SaveError.None, error, "同用户应可读回");
            Assert.AreEqual(42, loaded.Gold);
        }

        #endregion
    }
}
