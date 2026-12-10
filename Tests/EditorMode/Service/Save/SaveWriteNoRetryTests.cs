using System;
using System.Collections;
using System.IO;
using System.Threading;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Service.Save
{
    /// <summary>
    /// 写入韧性契约：存储写失败不自动重试，失败如实抛出，是否重试由上层决定。
    /// </summary>
    /// <remarks>口径文档见 <c>Documentation~/IoResilience.md</c>；同步写入口与异步入口共用 <c>SaveBlockCore</c>，不另设用例。</remarks>
    public class SaveWriteNoRetryTests
    {
        private const string FILE_NAME = "slot";
        private const string KEY = "key";

        /// <summary>
        /// 前 N 次流式原子写注入故障、其余透传本地实现的存储后端。
        /// </summary>
        private sealed class FlakyStorageBackend : FileSaveStorageBackend
        {
            private int _failuresRemaining;
            private int _writeAttempts;

            public int WriteAttempts => Volatile.Read(ref _writeAttempts);

            public FlakyStorageBackend(int failuresRemaining) => _failuresRemaining = failuresRemaining;

            public override void WriteAtomic(string filePath, Action<Stream> writeFile, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref _writeAttempts);
                if (Interlocked.Decrement(ref _failuresRemaining) >= 0)
                {
                    throw new GameException("simulated storage failure");
                }

                base.WriteAtomic(filePath, writeFile, cancellationToken);
            }
        }

        /// <summary>
        /// 块往返用数据。
        /// </summary>
        [Serializable]
        private sealed class ProbeData
        {
            public int Value;
        }

        private PlainSaveBackend _handler;
        private string _rootPath;

        [SetUp]
        public void SetUp()
        {
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-no-retry-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_rootPath);
            SaveBackend.s_OverrideBasePath = _rootPath;
            _handler = new PlainSaveBackend();
        }

        [TearDown]
        public void TearDown()
        {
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
                // 临时目录清理失败不影响用例结论
            }
        }

        [UnityTest]
        public IEnumerator SaveBlockAsync_WhenStorageWriteFails_ThrowsWithoutRetry() => AsyncTestSupport.WaitForTask(async () =>
        {
            var storage = new FlakyStorageBackend(2);
            _handler.StorageBackend = storage;

            await AsyncTestSupport.ThrowsAsync<GameException>(
                () => _handler.SaveBlockAsync(new ProbeData { Value = 1 }, FILE_NAME, KEY));

            Assert.AreEqual(1, storage.WriteAttempts, "失败的写入不得被自动重放");
        });

        [UnityTest]
        public IEnumerator SaveBlockAsync_AfterStorageWriteFailure_ExplicitCallerRetrySucceeds() => AsyncTestSupport.WaitForTask(async () =>
        {
            var storage = new FlakyStorageBackend(1);
            _handler.StorageBackend = storage;
            var data = new ProbeData { Value = 7 };

            await AsyncTestSupport.ThrowsAsync<GameException>(() => _handler.SaveBlockAsync(data, FILE_NAME, KEY));
            Assert.AreEqual(1, storage.WriteAttempts, "失败的写入不得被自动重放");

            await _handler.SaveBlockAsync(data, FILE_NAME, KEY);

            Assert.AreEqual(2, storage.WriteAttempts);
            Assert.AreEqual(7, _handler.LoadBlock<ProbeData>(FILE_NAME, KEY).Value, "上层显式重试必须落地");
        });
    }
}
