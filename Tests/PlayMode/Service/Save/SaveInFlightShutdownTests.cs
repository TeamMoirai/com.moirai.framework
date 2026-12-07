using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Debugger;
using Moirai.Atropos.Save;
using NUnit.Framework;
using Testing;
using UnityEngine.TestTools;

namespace Service.Save
{
    /// <summary>
    /// 写入进行中关闭世界（失败注入）：不产生半档、无临时文件与 journal 残留、关闭完成后不再派发存档回调。
    /// </summary>
    /// <remarks>
    /// 闸门存储后端把写入挂起在指定时点，模拟"写入进行中"请求关闭。时序依赖真实 PlayerLoop——UniTask 续体泵先于行为
    /// <c>Update</c>（主线程派发器的泵），EditMode 复现不了，故归 L2。夹具自建隔离世界，不触碰 <see cref="GameServices.Default"/>。
    /// </remarks>
    public class SaveInFlightShutdownTests
    {
        private const string FILE_NAME = "slot";
        private const string FOLDER_NAME = "Slots";
        private const string KEY = "profile";

        private sealed class ProbeData
        {
            public int Value;
        }

        /// <summary>
        /// 闸门存储后端：原子写入口挂起直至放行；<see cref="IsCancellable"/> 取假模拟已过提交点、不可再取消的写入。
        /// </summary>
        private sealed class GatedStorageBackend : FileSaveStorageBackend
        {
            internal readonly ManualResetEventSlim Entered = new ManualResetEventSlim(false);
            internal readonly ManualResetEventSlim Released = new ManualResetEventSlim(true);
            internal volatile bool IsCancellable = true;

            public override void WriteAtomic(string filePath, Action<Stream> writeFile, CancellationToken cancellationToken)
            {
                Entered.Set();
                if (!Released.Wait(TimeSpan.FromSeconds(30)))
                {
                    throw new TimeoutException("Gated write was never released.");
                }

                base.WriteAtomic(filePath, writeFile, IsCancellable ? cancellationToken : CancellationToken.None);
            }
        }

        /// <summary>
        /// 调试器契约替身（存档处理器的硬依赖；不触达全局调试器外观）。
        /// </summary>
        private sealed class NullDebuggerService : ServiceBase, IDebuggerService
        {
            public bool ActiveWindow { get; set; }
            public bool ShowFullWindow { get; set; }
            public DebuggerWindowRegistry WindowRegistry => null;
            public DebuggerLogCapture LogCapture => null;

            public void RegisterDebuggerWindow(string path, IDebuggerWindow window, params object[] args)
            {
            }

            public bool UnregisterDebuggerWindow(string path) => true;
            public IDebuggerWindow GetDebuggerWindow(string path) => null;
            public bool SelectDebuggerWindow(string path) => false;

            protected override void OnShutdown()
            {
            }
        }

        private ServiceWorld _world;
        private PlainSaveHandler _handler;
        private GatedStorageBackend _backend;
        private SavePaths _paths;
        private string _rootPath;
        private List<string> _callbacks;

        [SetUp]
        public void SetUp()
        {
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-inflight-shutdown-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_rootPath);
            SaveServiceHandler.s_OverrideBasePath = _rootPath;
            _paths = SavePathResolver.ResolveSavePaths(FILE_NAME, FOLDER_NAME);

            _handler = new PlainSaveHandler();
            _backend = new GatedStorageBackend();
            _handler.StorageBackend = _backend;
            _world = new ServiceWorld { ShutdownBudget = new ShutdownBudget(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)) };
            _world.Register(EServiceScopeKind.App, typeof(IDebuggerService), new NullDebuggerService());
            _world.Register(EServiceScopeKind.App, _handler);
            _world.Initialize();

            _callbacks = new List<string>();
            EventBus.Subscribe<SaveBlockChangedEvent>(OnBlockChanged);
            EventBus.Subscribe<SaveSlotChangedEvent>(OnSlotChanged);
        }

        [TearDown]
        public void TearDown()
        {
            EventBus.Unsubscribe<SaveBlockChangedEvent>(OnBlockChanged);
            EventBus.Unsubscribe<SaveSlotChangedEvent>(OnSlotChanged);
            _backend.Released.Set();
            _world?.Dispose();
            GameAppSettings.s_ServiceShutdownTimeoutForTests = null;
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
                // 临时目录清理失败不影响用例结论
            }
        }

        private void OnBlockChanged(in SaveBlockChangedEvent evt) => _callbacks.Add("BlockChanged");
        private void OnSlotChanged(in SaveSlotChangedEvent evt) => _callbacks.Add("SlotChanged");

        [UnityTest]
        public IEnumerator DisposeAsync_WriteInFlight_WaitsForDrainAndDispatchesCallbacksBeforeShutdown()
        {
            return UniTask.ToCoroutine(async () =>
            {
                WriteBaseline();
                _backend.IsCancellable = false;
                Task save = StartGatedWrite();

                Task dispose = BeginDispose();
                Assert.IsFalse(dispose.IsCompleted, "在途写入未排空前关闭不得完成");

                _backend.Released.Set();
                await UniTask.WaitUntil(() => dispose.IsCompleted && save.IsCompleted);

                Assert.AreEqual(2, new PlainSaveHandler().LoadBlock<ProbeData>(FILE_NAME, KEY, FOLDER_NAME).Value,
                    "排空放行的写入必须完整落盘");
                AssertSaveDirectoryClean();
                CollectionAssert.AreEqual(new[] { "BlockChanged", "SlotChanged" }, _callbacks,
                    "排空期间入队的存档回调必须在关闭完成前派发");

                await LetMainThreadPump();
                Assert.AreEqual(2, _callbacks.Count, "关闭完成后不得再派发存档回调");
            });
        }

        [UnityTest]
        public IEnumerator DisposeAsync_WriteBeforeCommitPoint_CancelsWriteAndKeepsOldFile()
        {
            return UniTask.ToCoroutine(async () =>
            {
                byte[] before = WriteBaseline();
                Task save = StartGatedWrite();

                Task dispose = BeginDispose();
                Assert.IsFalse(dispose.IsCompleted, "在途写入未排空前关闭不得完成");

                _backend.Released.Set();
                await UniTask.WaitUntil(() => dispose.IsCompleted && save.IsCompleted);

                Assert.IsTrue(IsCancelled(save), "未过提交点的写入必须被服务令牌取消");
                CollectionAssert.AreEqual(before, File.ReadAllBytes(_paths.SaveFilePath), "被取消的写入不得改动原档");
                AssertSaveDirectoryClean();
                Assert.IsEmpty(_callbacks, "被取消的写入不得派发已保存回调");

                await LetMainThreadPump();
                Assert.IsEmpty(_callbacks, "关闭完成后不得再派发存档回调");
            });
        }

        [UnityTest]
        public IEnumerator DisposeAsync_DrainBudgetExceeded_CancelledWriteLeavesNoPartialFile()
        {
            return UniTask.ToCoroutine(async () =>
            {
                // 容器外围预算先耗尽：记一次 Fatal 后放弃等待、放行同步收尾
                UtfLogExpect.Error();
                GameAppSettings.s_ServiceShutdownTimeoutForTests = TimeSpan.FromSeconds(10);
                _world.ShutdownBudget = new ShutdownBudget(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(50));
                byte[] before = WriteBaseline();
                Task save = StartGatedWrite();

                Task dispose = BeginDispose();
                await UniTask.WaitUntil(() => dispose.IsCompleted);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(_paths.SaveFilePath), "排空超时瞬间原档必须完好");

                _backend.Released.Set();
                await UniTask.WaitUntil(() => save.IsCompleted);

                Assert.IsTrue(IsCancelled(save), "预算耗尽后的在途写入必须被取消");
                CollectionAssert.AreEqual(before, File.ReadAllBytes(_paths.SaveFilePath), "取消的写入不得覆盖原档");
                AssertSaveDirectoryClean();
                Assert.IsEmpty(_callbacks, "预算耗尽的关闭不得派发已保存回调");

                await LetMainThreadPump();
                Assert.IsEmpty(_callbacks, "关闭完成后不得再派发存档回调");
            });
        }

        [UnityTest]
        public IEnumerator DisposeAsync_ComponentWriteInFlight_WaitsForDrain()
        {
            return UniTask.ToCoroutine(async () =>
            {
                WriteBaseline();
                _backend.IsCancellable = false;
                _backend.Released.Reset();
                Task upsert = _handler.UpsertRawBlocksAsync(_paths,
                        new List<SaveBlockEntry> { new SaveBlockEntry("component", 1, SaveBackendIds.JSON, new byte[] { 1, 2, 3 }) },
                        CancellationToken.None)
                    .AsTask();
                await UniTask.WaitUntil(() => _backend.Entered.IsSet);

                Task dispose = BeginDispose();
                Assert.IsFalse(dispose.IsCompleted, "组件块写入在途时关闭不得完成");

                _backend.Released.Set();
                await UniTask.WaitUntil(() => dispose.IsCompleted && upsert.IsCompleted);
                Assert.IsFalse(upsert.IsFaulted, "排空放行的组件块写入必须完成");

                AssertSaveDirectoryClean();
                CollectionAssert.AreEqual(new[] { "BlockChanged", "SlotChanged" }, _callbacks,
                    "组件块写入的回调必须在关闭完成前派发");

                await LetMainThreadPump();
                Assert.AreEqual(2, _callbacks.Count, "关闭完成后不得再派发存档回调");
            });
        }

        /// <summary>
        /// 同步写入一份完整旧档（闸门常开直通），返回其字节并清空回调记录。
        /// </summary>
        private byte[] WriteBaseline()
        {
            _handler.SaveBlock(new ProbeData { Value = 1 }, FILE_NAME, KEY, FOLDER_NAME);
            _callbacks.Clear();
            return File.ReadAllBytes(_paths.SaveFilePath);
        }

        /// <summary>
        /// 关闸后发起一次异步块写入，等到写入停在闸门再返回。
        /// </summary>
        private Task StartGatedWrite()
        {
            _backend.Entered.Reset();
            _backend.Released.Reset();
            Task save = _handler.SaveBlockAsync(new ProbeData { Value = 2 }, FILE_NAME, KEY, FOLDER_NAME).AsTask();
            Assert.IsTrue(_backend.Entered.Wait(TimeSpan.FromSeconds(30)), "写入未进入闸门");
            return save;
        }

        private Task BeginDispose() => _world.DisposeAsync().AsTask();

        /// <summary>
        /// 让主线程派发器与 UniTask 泵各跑至少一轮。
        /// </summary>
        private static async UniTask LetMainThreadPump()
        {
            await UniTask.Yield();
            await UniTask.Yield();
            MainThreadDispatcher.Pump();
        }

        /// <summary>
        /// 存档目录只剩主档：无临时文件、无 journal 残留。
        /// </summary>
        private void AssertSaveDirectoryClean()
        {
            string[] files = Directory.GetFiles(Path.GetDirectoryName(_paths.SaveFilePath));
            Assert.AreEqual(1, files.Length, "存档目录不得残留临时文件或 journal：" + string.Join(",", files));
            StringAssert.AreEqualIgnoringCase(_paths.SaveFilePath, files[0]);
        }

        /// <summary>
        /// 任务以取消收尾（Task 取消态，或唯一异常为 <see cref="OperationCanceledException"/>）。
        /// </summary>
        private static bool IsCancelled(Task task)
        {
            return task.IsCanceled || task.Exception?.InnerExceptions.Count == 1 &&
                task.Exception.InnerExceptions[0] is OperationCanceledException;
        }
    }
}
