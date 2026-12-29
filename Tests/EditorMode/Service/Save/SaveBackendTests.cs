using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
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
    /// <see cref="SaveBackend"/> 文件管线测试（经框架内置 <see cref="PlainSaveBackend"/> 消费同步核心路径）：多块容器往返与合并、 <br />
    /// 原子写入与覆盖、孤儿临时文件清扫、 <br />
    /// 版本化文件头校验（v2 / v1 旧档作废）、损坏兜底分型、块键与路径参数校验、删除与槽位/块枚举、外观兼容映射与降级契约。
    /// </summary>
    /// <remarks>
    /// 经 <c>s_OverrideBasePath</c> 将存档根指向临时目录（<c>InternalsVisibleTo</c> 暴露 internal 管线入口），全流程真实文件 IO。 <br />
    /// 错误日志断言经 <see cref="LogUtility.onMessageLogged"/> 事件捕获（Handler 无关）； <br />
    /// DefaultLogSink 同步链路下另补 <c>LogAssert.Expect</c> 消除 UTF 的未预期日志拦截。
    /// </remarks>
    public class SaveBackendTests
    {
        [Serializable]
        private sealed class SaveData
        {
            public int Gold;
            public string PlayerName;
        }

        /// <summary>测试用存档文件夹名（在覆盖根目录下创建）。</summary>
        private const string TestFolder = "Slots";

        private PlainSaveBackend _handler;
        private string _rootPath;
        private List<(ELogLevel Level, string Message)> _capturedLogs;

        [SetUp]
        public void SetUp()
        {
            _handler = new PlainSaveBackend();
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-handler-tests-" + Guid.NewGuid().ToString("N"));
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
        /// 在 <see cref="TestFolder"/> 下解析目标存档路径。
        /// </summary>
        private SavePaths Paths(string fileName)
        {
            return SavePathResolver.ResolveSavePaths(fileName, TestFolder);
        }

        #region 写入与往返 [SAVE / ROUNDTRIP]

        [Test]
        public void SaveBlock_ThenTryLoad_RoundTrips()
        {
            var paths = Paths("slot");
            var data = new SaveData { Gold = 4321, PlayerName = "Moirai" };

            _handler.SaveBlockCore(paths, SaveServiceDefaults.MAIN_BLOCK_KEY, data, SaveBackendIds.JSON, 1, CancellationToken.None);

            SaveError error = _handler.TryLoadBlockCore<SaveData>(paths, SaveServiceDefaults.MAIN_BLOCK_KEY, out SaveData loaded);
            Assert.AreEqual(SaveError.None, error);
            Assert.AreEqual(4321, loaded.Gold);
            Assert.AreEqual("Moirai", loaded.PlayerName);
        }
        #endregion

        #region 孤儿临时文件清扫 [ORPHAN CLEANUP]
        #endregion

        #region 损坏与格式校验兜底 [CORRUPTION / FORMAT]
        #endregion

        #region 多块语义 [MULTI-BLOCK SEMANTICS]
        [Test]
        public void SaveBlock_UpsertReplacesByKey_KeepsOthers()
        {
            var paths = Paths("slot");
            _handler.SaveBlockCore(paths, "stats", new SaveData { Gold = 1, PlayerName = "v1" }, SaveBackendIds.JSON, 1, CancellationToken.None);
            _handler.SaveBlockCore(paths, "inventory", new SaveData { Gold = 2, PlayerName = "inv" }, SaveBackendIds.JSON, 1, CancellationToken.None);
            _handler.SaveBlockCore(paths, "stats", new SaveData { Gold = 3, PlayerName = "v2" }, SaveBackendIds.JSON, 1, CancellationToken.None);

            SaveError error = _handler.TryLoadBlockCore<SaveData>(paths, "stats", out SaveData stats);
            SaveError inventoryError = _handler.TryLoadBlockCore<SaveData>(paths, "inventory", out SaveData inventory);

            Assert.AreEqual(SaveError.None, error);
            Assert.AreEqual(3, stats.Gold, "同键写入应替换旧块");
            Assert.AreEqual(SaveError.None, inventoryError, "替换不应影响其它块");
            Assert.AreEqual("inv", inventory.PlayerName);
        }
        #endregion

        #region 块键校验 [BLOCK KEY VALIDATION]
        #endregion

        #region 同步块级 API [SYNC BLOCK FACADE]
        #endregion

        #region 便捷映射与降级 [FACADE QUICK MAP / DEGRADATION]

        /// <summary>
        /// 经生成的 <c>Internal_UseHandler</c> 直设外观处理器（Handler 属性 setter 拒绝 null，降级契约测试需要 null 态）。
        /// </summary>
        private static void SetHandler(SaveBackend value) => SaveService.Internal_UseHandler(value);
        [Test]
        public void Facade_HandlerNotReady_Save_ThrowsInvalidOperation()
        {
            // 写路径 fail-fast：处理器未就绪时访问器直接抛 InvalidOperationException，禁止静默丢档
            SetHandler(null);

            Assert.Throws<InvalidOperationException>(() => GameApp.Save.SaveBlock(new SaveData { Gold = 1 }, "slot", "stats", TestFolder));
            Assert.Throws<InvalidOperationException>(() => GameApp.Save.Save(new SaveData { Gold = 1 }, "slot", TestFolder));
            Assert.Throws<InvalidOperationException>(() => GameApp.Save.SaveMetadata(new SaveMetadata(), "slot", TestFolder));
        }
        #endregion

        #region 路径参数校验 [ARGUMENT VALIDATION]
        [Test]
        public void Validate_PathTraversalFileName_Throws()
        {
            // ".." 穿越段与正斜杠分隔符在所有平台都拦截，无条件断言
            Assert.Throws<ArgumentException>(() => SavePathResolver.ResolveSavePaths("../evil", TestFolder),
                "穿越段任何平台都必须拦截");
            Assert.Throws<ArgumentException>(() => SavePathResolver.ResolveSavePaths("sub/dir/evil", TestFolder),
                "路径分隔符任何平台都必须拦截");

            // 反斜杠是 Windows 的目录分隔符；POSIX 家族里它是合法文件名字符，运行时按平台字符集放行。
            // 恢复条件：在 Windows 平台运行，或运行时改用跨平台并集字符集（见评审底稿 P2 记录）。
            if (Array.IndexOf(Path.GetInvalidFileNameChars(), '\\') < 0 && Path.AltDirectorySeparatorChar != '\\')
            {
                Assert.Ignore("反斜杠在当前平台是合法文件名字符，运行时按平台字符集放行；恢复条件：Windows 平台或跨平台并集字符集");
            }

            Assert.Throws<ArgumentException>(() => SavePathResolver.ResolveSavePaths(@"sub\dir\evil", TestFolder),
                "反斜杠分隔符在本平台必须拦截");
        }
        #endregion

        #region 删除与槽位枚举 [DELETE / LISTING]
        [Test]
        public void GetSaveFiles_ListsSlots_NewestFirst()
        {
            var oldPath = Paths("slot_old");
            var newPath = Paths("slot_new");
            _handler.SaveBlockCore(oldPath, SaveServiceDefaults.MAIN_BLOCK_KEY, new SaveData { Gold = 1, PlayerName = "old" }, SaveBackendIds.JSON, 1, CancellationToken.None);
            _handler.SaveBlockCore(newPath, SaveServiceDefaults.MAIN_BLOCK_KEY, new SaveData { Gold = 2, PlayerName = "new" }, SaveBackendIds.JSON, 1, CancellationToken.None);

            // 控制时间戳使顺序确定（SaveCore 间隔过短时文件系统时间精度不足）
            File.SetLastWriteTimeUtc(oldPath.SaveFilePath, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(newPath.SaveFilePath, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));

            SaveFileInfo[] files = _handler.GetSaveFiles(TestFolder);
            Assert.AreEqual(2, files.Length, "应枚举出两个存档槽位");
            Assert.AreEqual("slot_new", files[0].FileName, "应按最后写入时间倒序（最近优先）");
            Assert.AreEqual("slot_old", files[1].FileName);
            Assert.Greater(files[0].SizeBytes, 0L, "元数据应携带文件大小");
            Assert.AreEqual(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), files[0].LastWriteTimeUtc);
        }
        #endregion

        #region 原始块读取 [RAW BLOCK READ]

        [Test]
        public void ReadRawBlocks_RoundTrip_ReturnsAllHealthyBlocks()
        {
            var paths = Paths("slot");
            _handler.SaveBlockCore(paths, SaveServiceDefaults.MAIN_BLOCK_KEY, new SaveData { Gold = 7, PlayerName = "main" }, SaveBackendIds.JSON, 1, CancellationToken.None);
            _handler.SaveBlockCore(paths, "stats", new SaveData { Gold = 99, PlayerName = "stats" }, SaveBackendIds.JSON, 1, CancellationToken.None);

            Dictionary<string, byte[]> blocks = _handler.ReadRawBlocks(paths);
            Assert.AreEqual(2, blocks.Count);
            Assert.IsTrue(blocks.ContainsKey(SaveServiceDefaults.MAIN_BLOCK_KEY));
            Assert.IsTrue(blocks.ContainsKey("stats"));

            // 与类型化读取同一载荷来源——反序列化内容一致
            SaveData stats = SaveSerializerRegistry.GetRequired(SaveBackendIds.JSON).Deserialize<SaveData>(blocks["stats"]);
            Assert.AreEqual(99, stats.Gold);
            Assert.AreEqual("stats", stats.PlayerName);
        }
        #endregion

        /// <summary>
        /// 向缓冲区写入指定版本号的文件头字节（长度/CRC 由参数控制）。
        /// </summary>
        private static void WriteHeaderBytes(byte[] destination, int version)
        {
            WriteHeaderBytes(destination, version, destination.Length - SaveFileHeader.Size, 0u);
        }

        /// <summary>
        /// 向缓冲区写入完整文件头字节（v2 32B 布局）。
        /// </summary>
        private static void WriteHeaderBytes(byte[] destination, int version, int payloadLength, uint payloadCrc)
        {
            destination[0] = (byte)'M';
            destination[1] = (byte)'R';
            destination[2] = (byte)'S';
            destination[3] = (byte)'A';
            destination[4] = (byte)version;
            destination[5] = (byte)(version >> 8);
            destination[6] = (byte)(version >> 16);
            destination[7] = (byte)(version >> 24);
            for (int i = 8; i < 16; i++)
            {
                destination[i] = 0x01; // 正 ticks
            }

            destination[16] = (byte)payloadLength;
            destination[17] = (byte)(payloadLength >> 8);
            destination[18] = (byte)(payloadLength >> 16);
            destination[19] = (byte)(payloadLength >> 24);
            destination[20] = (byte)payloadCrc;
            destination[21] = (byte)(payloadCrc >> 8);
            destination[22] = (byte)(payloadCrc >> 16);
            destination[23] = (byte)(payloadCrc >> 24);
            destination[28] = 0; // flags
            destination[29] = 0;
            destination[30] = 0;
            destination[31] = 0;
        }
    }
}
