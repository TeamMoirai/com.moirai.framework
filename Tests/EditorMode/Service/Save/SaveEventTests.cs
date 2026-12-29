using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
    /// 事件 API 测试：事件触发时机/次数/参数、失败事件阶段分型、后台线程派发主线程化、进度批次判定。
    /// </summary>
    /// <remarks>
    /// 全部经 internal 同步核心路径在主线程内联派发断言（EditMode 主线程 = <c>MainThreadDispatcher.IsMainThread</c>）； <br />
    /// 后台派发用 <c>Task.Run</c> + <c>MainThreadDispatcher.Pump()</c> 确定性验证入队路径。 <br />
    /// 错误日志断言经 <see cref="LogUtility.onMessageLogged"/> 事件捕获（Handler 无关）； <br />
    /// DefaultLogSink 同步链路下另补 <c>LogAssert.Expect</c> 消除 UTF 的未预期日志拦截。
    /// </remarks>
    public class SaveEventTests
    {
        [Serializable]
        private sealed class SaveData
        {
            public int Gold;
            public string PlayerName;
        }

        private const string TestFolder = "Slots";

        private PlainSaveBackend _handler;
        private string _rootPath;
        private List<(ELogLevel Level, string Message)> _capturedLogs;

        private List<SaveSlotChangedEvent> _slotEvents;
        private List<SaveBlockChangedEvent> _blockSavedEvents;
        private List<SaveBlockChangedEvent> _blockDeletedEvents;
        private List<SaveFailedEvent> _saveFailedEvents;
        private List<SaveFailedEvent> _loadFailedEvents;

        [SetUp]
        public void SetUp()
        {
            _handler = new PlainSaveBackend();
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-event-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_rootPath);
            SaveBackend.s_OverrideBasePath = _rootPath;

            _capturedLogs = new List<(ELogLevel, string)>();
            LogUtility.onMessageLogged += CaptureLog;

            _slotEvents = new List<SaveSlotChangedEvent>();
            _blockSavedEvents = new List<SaveBlockChangedEvent>();
            _blockDeletedEvents = new List<SaveBlockChangedEvent>();
            _saveFailedEvents = new List<SaveFailedEvent>();
            _loadFailedEvents = new List<SaveFailedEvent>();
            EventBus.Subscribe<SaveSlotChangedEvent>(OnSlotChangedBusBridge);
            EventBus.Subscribe<SaveBlockChangedEvent>(OnBlockSavedSavedBridge);
            EventBus.Subscribe<SaveBlockChangedEvent>(OnBlockDeletedDeletedBridge);
            EventBus.Subscribe<SaveFailedEvent>(OnSaveFailedSaveBridge);
            EventBus.Subscribe<SaveFailedEvent>(OnLoadFailedLoadBridge);
        }

        [TearDown]
        public void TearDown()
        {
            EventBus.Unsubscribe<SaveSlotChangedEvent>(OnSlotChangedBusBridge);
            EventBus.Unsubscribe<SaveBlockChangedEvent>(OnBlockSavedSavedBridge);
            EventBus.Unsubscribe<SaveBlockChangedEvent>(OnBlockDeletedDeletedBridge);
            EventBus.Unsubscribe<SaveFailedEvent>(OnSaveFailedSaveBridge);
            EventBus.Unsubscribe<SaveFailedEvent>(OnLoadFailedLoadBridge);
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

        private void OnSlotChanged(SaveSlotChangedEvent evt) => _slotEvents.Add(evt);
        private void OnBlockSaved(in SaveBlockChangedEvent evt) => _blockSavedEvents.Add(evt);
        private void OnBlockSavedSavedBridge(in SaveBlockChangedEvent evt) { if (evt.Kind == SaveBlockChangedEvent.ESaveBlockChangeKind.Saved) OnBlockSaved(evt); }
        private void OnBlockDeletedDeletedBridge(in SaveBlockChangedEvent evt) { if (evt.Kind == SaveBlockChangedEvent.ESaveBlockChangeKind.Deleted) OnBlockDeleted(evt); }
        private void OnSaveFailedSaveBridge(in SaveFailedEvent evt) { if (evt.Operation == SaveFailedEvent.ESaveFailureOperation.Save) OnSaveFailed(evt); }
        private void OnLoadFailedLoadBridge(in SaveFailedEvent evt) { if (evt.Operation == SaveFailedEvent.ESaveFailureOperation.Load) OnLoadFailed(evt); }
        private void OnBlockDeleted(in SaveBlockChangedEvent evt) => _blockDeletedEvents.Add(evt);
        private void OnSaveFailed(SaveFailedEvent evt) => _saveFailedEvents.Add(evt);
        private void OnLoadFailed(SaveFailedEvent evt) => _loadFailedEvents.Add(evt);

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

        #region 块与槽位事件 [BLOCK / SLOT EVENTS]

        [Test]
        public void SaveBlockCore_FiresBlockSaved_AndSlotSaved()
        {
            var paths = Paths("slot");
            _handler.SaveBlockCore(paths, "stats", new SaveData { Gold = 5, PlayerName = "Moirai" }, SaveBackendIds.JSON, 1, CancellationToken.None);

            Assert.AreEqual(1, _blockSavedEvents.Count, "块保存事件应恰好触发一次");
            SaveBlockChangedEvent blockArgs = _blockSavedEvents[0];
            Assert.AreEqual("slot", blockArgs.FileName);
            Assert.AreEqual(TestFolder, blockArgs.FolderName);
            Assert.AreEqual("stats", blockArgs.Key);
            Assert.AreEqual(SaveBackendIds.JSON, blockArgs.Backend);
            Assert.Greater(blockArgs.SizeBytes, 0);

            Assert.AreEqual(1, _slotEvents.Count, "槽位写入事件应恰好触发一次");
            Assert.AreEqual(SaveSlotChangedEvent.ESaveSlotChangeKind.Saved, _slotEvents[0].Kind);
            Assert.AreEqual("slot", _slotEvents[0].FileName);
            Assert.AreEqual(TestFolder, _slotEvents[0].FolderName);
        }
        #endregion

        #region 失败事件 [FAILURE EVENTS]
        [Test]
        public void TryLoadBlockCore_CorruptedFile_FiresLoadFailed_HeaderValidation()
        {
            var paths = Paths("slot");
            _handler.SaveBlockCore(paths, "stats", new SaveData { Gold = 1, PlayerName = "a" }, SaveBackendIds.JSON, 1, CancellationToken.None);
            _slotEvents.Clear();
            _blockSavedEvents.Clear();

            byte[] fileBytes = File.ReadAllBytes(paths.SaveFilePath);
            fileBytes[fileBytes.Length - 1] ^= 0xFF; // 翻转载荷末字节（整档 CRC 必失败，头校验优先整档拒绝）
            File.WriteAllBytes(paths.SaveFilePath, fileBytes);

            ExpectErrorLogForUtf();
            SaveError error = _handler.TryLoadBlockCore<SaveData>(paths, "stats", out _);

            Assert.AreEqual(SaveError.Corrupted, error);
            Assert.AreEqual(1, _loadFailedEvents.Count);
            Assert.AreEqual(SaveFailedEvent.ESaveFailureStage.HeaderValidation, _loadFailedEvents[0].Stage);
            Assert.AreEqual(SaveError.Corrupted, _loadFailedEvents[0].Error);
            Assert.IsNull(_loadFailedEvents[0].Key, "整档级失败不带块键");
        }
        #endregion

        #region 派发与进度 [DISPATCH / PROGRESS]

        [Test]
        public void Raise_FromBackgroundThread_DispatchesOnMainThread()
        {
            int mainThreadId = Thread.CurrentThread.ManagedThreadId;
            int eventThreadId = -1;
            EventBus.Subscribe<SaveBlockChangedEvent>((in SaveBlockChangedEvent e) => eventThreadId = Thread.CurrentThread.ManagedThreadId);
            try
            {
                // 后台线程触发：事件不内联（入队等待主线程泵）
                Task raiseTask = Task.Run(() => SaveService.RaiseBlockSaved("slot", TestFolder, "stats", SaveBackendIds.JSON, 8));
                raiseTask.Wait(TimeSpan.FromSeconds(10));
                Assert.AreEqual(-1, eventThreadId, "后台线程触发时应入队而非内联");

                MainThreadDispatcher.Pump();
                Assert.AreEqual(mainThreadId, eventThreadId, "入队事件应在主线程泵内派发");
            }
            finally
            {
                EventBus.Clear<SaveBlockChangedEvent>();
            }
        }
        #endregion

	private void OnSlotChangedBusBridge(in SaveSlotChangedEvent e) => OnSlotChanged(e);

    }
}
