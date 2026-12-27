using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Localization;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine.TestTools;
using static Moirai.Atropos.LogSink;

namespace Service.Localization
{
    /// <summary>
    /// 本地化第二波生产特性测试：异步装载（LoadAsync）与按语言列懒装载契约。
    /// </summary>
    /// <remarks>首启语言由检测链（命令行 → 编辑器设置 → 存档 → 系统语言）决定、机器相关，需要「确实落在某语言」的用例一律经 <see cref="SeedEditorLanguage"/> 显式播种，不硬编码。 <br />
    /// </remarks>
    [TestFixture]
    public sealed class LocalizationWave2Tests
    {
        private static readonly Language English = Language.English;
        private static readonly Language Chinese = Language.ChineseSimplified;
        private static readonly Language Japanese = Language.Japanese;

        /// <summary>
        /// EditMode 无 SynchronizationContext：UniTask/Task 续体落线程池必败（NUnit 报 non-void return value 或主线程违例）。
        /// 统一经 <c>[UnityTest]</c> 协程泵 <c>UniTask.ToCoroutine</c> 执行 async 主体；断言异常原样上抛。
        /// </summary>
        private static IEnumerator WaitForTask(Func<UniTask> body) => UniTask.ToCoroutine(async () => await body());

        private readonly List<LocalizationBackend> _handlers = new List<LocalizationBackend>(2);
        private readonly List<(ELogLevel, string)> _logs = new List<(ELogLevel, string)>();
        private Action<ELogLevel, string, Exception> _logCallback;
        private string _originalEditorLanguage;

        [SetUp]
        public void SetUp()
        {
            // 默认播简体中文：首启检测链路 Editor 分支优先，机器/存档无关
            _originalEditorLanguage = LocalizationServiceSettings.EditorLanguage;
            SeedEditorLanguage(Chinese);

            // 捕获列表按用例清空：onMessageLogged 是全局事件，不清会把前面用例的日志算进来
            _logs.Clear();
            _logCallback = (level, message, _) => _logs.Add((level, message));
            LogUtility.onMessageLogged += _logCallback;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= _logCallback;

            for (var i = 0; i < _handlers.Count; i++)
            {
                ((IServiceLifecycle)_handlers[i])?.Destroy();
            }

            _handlers.Clear();
            LocalizationServiceSettings.EditorLanguage = _originalEditorLanguage;
        }

        private static void SeedEditorLanguage(Language language) => LocalizationServiceSettings.EditorLanguage = language.Code;

        private T Track<T>(T handler) where T : LocalizationBackend
        {
            // 夹具已在 SetUp 里把编辑器语言播成简体中文：把它钉给每一份探针，首启语言才与存档和机器无关
            handler.Engine.ApplyPreference(LocalizationServiceSettings.EditorLanguage, "EditorSetting");
            handler.Engine.RetryIntervalSeconds = 0f;
            ((IServiceLifecycle)handler).Initialize();
            _handlers.Add(handler);
            return handler;
        }

        private int CountWarnings(string fragment)
        {
            var count = 0;
            for (var i = 0; i < _logs.Count; i++)
            {
                if (_logs[i].Item1 == ELogLevel.Warning && _logs[i].Item2.Contains(fragment, StringComparison.Ordinal)) count++;
            }

            return count;
        }

        /// <summary>
        /// 构造整批数据源探针：languages 列序即词条列序，entries 为 (key, 各语言译文)。
        /// </summary>
        private static L10nProbeHandler CreateBatchProbe(Language[] languages, params (string key, string[] texts)[] entries)
        {
            var handler = new L10nProbeHandler { Languages = new List<Language>(languages) };
            foreach (var (key, texts) in entries)
            {
                handler.Strings[key] = new List<string>(texts);
            }

            return handler;
        }

        #region 异步装载 [ASYNC LOADING]

        [UnityTest]
        public IEnumerator LoadAsync_CompletesLoadAndResolvesLanguage() => WaitForTask(async () =>
        {
            var handler = Track(new AsyncProbeHandler());
            handler.Languages.AddRange(new[] { English, Chinese });
            handler.Strings["ui.title"] = new List<string> { "Title", "标题" };

            await handler.LoadAsync();

            Assert.IsTrue(handler.IsDataLoaded);
            Assert.IsFalse(handler.Engine.IsLoading);
            Assert.AreEqual(1, handler.AsyncLoadCallCount, "首启语言的列经异步口取一次");
            Assert.AreEqual(1, handler.ColumnLoadCount, "没被闸门拦住时异步口回落到同步读列");
            Assert.AreEqual("标题", handler.GetTextFromId("ui.title"));
        });

        [UnityTest]
        public IEnumerator LoadAsync_InFlight_DeduplicatesAndDefersSyncQueries() => WaitForTask(async () =>
        {
            var handler = Track(new AsyncProbeHandler());
            handler.Languages.AddRange(new[] { English, Chinese });
            handler.Strings["ui.title"] = new List<string> { "Title", "标题" };
            var gate = new UniTaskCompletionSource<Dictionary<string, string>>();
            handler.Gate = gate;

            var first = handler.LoadAsync();
            var second = handler.LoadAsync();
            Assert.IsTrue(handler.Engine.IsLoading);

            // 让出一拍：引擎读到语言头并向数据源请求首启语言的列（被闸门拦住在途）
            await UniTask.Yield();

            Assert.AreEqual(1, handler.AsyncLoadCallCount, "并发 LoadAsync 必须共享同一在途任务");

            // 在途期间同步查询按「未就绪」降级：返回 key、不触发第二次加载、不按缺译告警
            Assert.AreEqual("ui.title", handler.GetTextFromId("ui.title"));
            Assert.AreEqual(1, handler.AsyncLoadCallCount);
            Assert.AreEqual(0, handler.ColumnLoadCount);
            Assert.AreEqual(0, CountWarnings("is missing"), "数据未就绪的漏 key 不是缺译");

            gate.TrySetResult(new Dictionary<string, string> { ["ui.title"] = "标题" });
            await first;
            await second;

            Assert.IsFalse(handler.Engine.IsLoading);
            Assert.IsTrue(handler.IsDataLoaded);
            Assert.AreEqual("标题", handler.GetTextFromId("ui.title"));
        });

        [UnityTest]
        public IEnumerator LoadAsync_ReinjectsLocalizersOnceLoaded() => WaitForTask(async () =>
        {
            // 启动期预热：装载完成时场景里已登记的本地化器要被重注入一次，不必等下一次切换
            var handler = Track(new AsyncProbeHandler());
            handler.Languages.AddRange(new[] { English, Chinese });
            handler.Strings["ui.title"] = new List<string> { "Title", "标题" };
            var container = new UnityEngine.GameObject(nameof(LoadAsync_ReinjectsLocalizersOnceLoaded));
            var localizer = container.AddComponent<L10nProbeLocalizer>();
            handler.AddLocalizer(localizer);

            try
            {
                await handler.LoadAsync();

                Assert.AreEqual(1, localizer.LocalizeCount, "装载完成的首次落实要重注入已登记的本地化器");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(container);
            }
        });

        [UnityTest]
        public IEnumerator LoadAsync_WhenSourceKeepsFailing_StaysNotReadyAndRetries() => WaitForTask(async () =>
        {
            var handler = Track(new AsyncProbeHandler());
            // 数据源全空：异步装载完成后仍是未就绪，且允许再次 LoadAsync 重试

            UtfLogExpect.Error(); // "generate config first" 一次性报错
            await handler.LoadAsync();

            Assert.IsFalse(handler.IsDataLoaded);
            Assert.IsFalse(handler.Engine.IsLoading);
            Assert.AreEqual(1, handler.LoadCallCount);

            handler.Languages.AddRange(new[] { English });
            handler.Strings["ui.title"] = new List<string> { "Title" };
            await handler.LoadAsync();

            Assert.AreEqual(2, handler.LoadCallCount, "失败后必须允许再次装载");
            Assert.IsTrue(handler.IsDataLoaded);
            Assert.AreEqual("Title", handler.GetTextFromId("ui.title"));
        });

        [UnityTest]
        public IEnumerator Shutdown_WaitsForTheInFlightLoad() => WaitForTask(async () =>
        {
            // 异步关闭契约：在途装载收尾前不得放行同步兜底（那会把正在换入的列拦腰截断）
            var handler = Track(new AsyncProbeHandler());
            handler.Languages.AddRange(new[] { English, Chinese });
            handler.Strings["ui.title"] = new List<string> { "Title", "标题" };
            var gate = new UniTaskCompletionSource<Dictionary<string, string>>();
            handler.Gate = gate;

            var load = handler.LoadAsync();
            var shutdownDone = false;
            var shutdown = handler.OnShutdownAsync(CancellationToken.None).ContinueWith(() => shutdownDone = true);
            await UniTask.Yield();

            Assert.IsTrue(handler.Engine.IsLoading, "在途装载尚未收尾");
            Assert.IsFalse(shutdownDone, "在途装载收尾前，关闭等待不得提前放行");
            Assert.IsFalse(handler.IsDataLoaded);

            gate.TrySetResult(new Dictionary<string, string> { ["ui.title"] = "标题" });
            await load;
            await shutdown;

            Assert.IsTrue(shutdownDone, "装载收尾后关闭等待随即完成");
            Assert.IsTrue(handler.IsDataLoaded, "关闭等待放行前装载已完成换入");
        });

        #endregion

        #region 按语言列加载 [PER-LANGUAGE COLUMNS]

        [Test]
        public void PerLanguage_FirstQuery_LoadsHeaderAndOnlyNeededColumns()
        {
            var handler = CreateTrilingualProbe();

            handler.ChangeLanguage(Chinese);

            // 只装载当前语言列
            CollectionAssert.AreEquivalent(new[] { "zh-Hans" }, handler.LoadedColumnCodes);
            Assert.AreEqual("标题", handler.GetTextFromId("ui.title"));
            Assert.AreEqual(0, CountColumnLoads(handler, "en"), "当前列填全时别的语言列一次都不该取源");
        }

        [Test]
        public void PerLanguage_Switch_LoadsTargetColumnLazilyOnlyOnce()
        {
            var handler = CreateTrilingualProbe();

            handler.ChangeLanguage(Chinese); // 首启落在播种的中文：装载 zh-Hans 一列
            handler.LoadedColumnCodes.Clear();

            handler.ChangeLanguage(Japanese);
            Assert.AreEqual(1, CountColumnLoads(handler, "ja"), "日语列按需装载且只装一次");
            Assert.AreEqual("タイトル", handler.GetTextFromId("ui.title"));

            handler.ChangeLanguage(Chinese);
            Assert.AreEqual(0, CountColumnLoads(handler, "zh-Hans"), "已装载的列切换回来不得重取源");
            Assert.AreEqual(0, CountColumnLoads(handler, "en"), "没被查到的语言列不应被装载");
        }

        [Test]
        public void PerLanguage_MissingColumn_FailsSwitchAndKeepsCurrent()
        {
            SeedEditorLanguage(English);
            var handler = Track(new PerLanguageProbeHandler());
            handler.Header.AddRange(new[] { English, Chinese });
            handler.Columns["en"] = new Dictionary<string, string> { ["ui.title"] = "Title" };
            // zh-Hans 列返回 null：视为暂缺可重试，切换必须被拒绝

            _ = handler.EntryCount; // 首启：英语列正常装载
            var before = handler.CurrentLanguage;
            Assert.AreEqual(English, before);

            UtfLogExpect.Error();
            handler.ChangeLanguage(Chinese);

            Assert.AreEqual(before, handler.CurrentLanguage, "目标列装载失败必须保持当前语言");
        }

        [Test]
        public void PerLanguage_EmptyColumn_IsLoadedOnceAndWarnsOnMiss()
        {
            SeedEditorLanguage(English);
            var handler = Track(new PerLanguageProbeHandler());
            handler.Header.AddRange(new[] { English, Chinese });
            handler.Columns["en"] = new Dictionary<string, string> { ["ui.title"] = "Title" };
            handler.Columns["zh-Hans"] = new Dictionary<string, string>(); // 已加载的空列：不重试

            _ = handler.EntryCount; // 首启英文
            handler.ChangeLanguage(Chinese);
            Assert.AreEqual(1, CountColumnLoads(handler, "zh-Hans"));

            handler.ChangeLanguage(English);
            handler.ChangeLanguage(Chinese);
            Assert.AreEqual(1, CountColumnLoads(handler, "zh-Hans"), "空列只装一次，不许反复取源");

            // 空列里的 key 属真缺译：露 key 并告警
            Assert.AreEqual("ui.title", handler.GetTextFromId("ui.title"));
            Assert.AreEqual(1, CountWarnings("'ui.title' is missing"), "空列里的 key 只告警一次");
        }

        /// <summary>
        /// 列模型只读当前语言列：别的语言那一列压根没装载，缺译时无从托底，直接露 key。
        /// </summary>
        [Test]
        public void PerLanguage_BlankEntry_ExposesKeyWithoutReadingOtherLanguages()
        {
            var handler = CreateTrilingualProbe();
            handler.Columns["zh-Hans"]["ui.title"] = null; // 中文列该格缺译，英文列有现成译文
            handler.Columns["en"]["ui.english-only"] = "Only"; // 中文列压根没有这条 key

            handler.ChangeLanguage(Chinese);

            Assert.AreEqual("ui.title", handler.GetTextFromId("ui.title"), "缺译原样露 key");
            Assert.IsFalse(handler.Has("ui.english-only"), "列模式的 key 集只认已装载的本列");

            Assert.AreEqual(0, CountColumnLoads(handler, "en"), "取值不得把别的语言列拉进来");
            CollectionAssert.AreEquivalent(new[] { "zh-Hans" }, handler.LoadedColumnCodes);
        }

        [Test]
        public void PerLanguage_ColumnException_FailsSwitchAndReportsTheCause()
        {
            // 数据源取列时抛出：与返回 null 同待遇（拒绝切换），且日志里能读到真实原因
            SeedEditorLanguage(English);
            var handler = Track(new PerLanguageProbeHandler());
            handler.Header.AddRange(new[] { English, Chinese });
            handler.Columns["en"] = new Dictionary<string, string> { ["ui.title"] = "Title" };

            _ = handler.EntryCount; // 首启：英语列正常装载
            handler.ThrowOnColumn = new InvalidOperationException("column read failed");
            UtfLogExpect.Error();
            handler.ChangeLanguage(Chinese);

            Assert.AreEqual(English, handler.CurrentLanguage, "取列抛出必须保持当前语言");
            Assert.IsTrue(HasLog(ELogLevel.Error, "column read failed"));
        }

        private bool HasLog(ELogLevel level, string fragment)
        {
            for (var i = 0; i < _logs.Count; i++)
            {
                if (_logs[i].Item1 == level && _logs[i].Item2.Contains(fragment, StringComparison.Ordinal)) return true;
            }

            return false;
        }

        private PerLanguageProbeHandler CreateTrilingualProbe()
        {
            var handler = Track(new PerLanguageProbeHandler());
            handler.Header.AddRange(new[] { English, Chinese, Japanese });
            handler.Columns["en"] = new Dictionary<string, string> { ["ui.title"] = "Title" };
            handler.Columns["zh-Hans"] = new Dictionary<string, string> { ["ui.title"] = "标题" };
            handler.Columns["ja"] = new Dictionary<string, string> { ["ui.title"] = "タイトル" };
            return handler;
        }

        private static int CountColumnLoads(PerLanguageProbeHandler handler, string code)
        {
            var count = 0;
            for (var i = 0; i < handler.LoadedColumnCodes.Count; i++)
            {
                if (handler.LoadedColumnCodes[i] == code) count++;
            }

            return count;
        }

        #endregion

        #region RTL 识别 [RTL DETECTION]

        [Test]
        public void RightToLeft_RecognizedByLanguageCode()
        {
            Assert.IsTrue(Language.Arabic.IsRightToLeft);
            Assert.IsTrue(Language.Hebrew.IsRightToLeft);
            // 白名单只有 ar/he 两个：同属阿拉伯文字系统的波斯语、乌尔都语按现状不判 RTL（扩名单时连产码与文档一起改）
            Assert.IsFalse(new Language("Farsi", "fa").IsRightToLeft);
            Assert.IsFalse(new Language("Urdu", "ur").IsRightToLeft);
            Assert.IsFalse(Language.English.IsRightToLeft);
            Assert.IsFalse(Language.ChineseSimplified.IsRightToLeft);
            Assert.IsFalse(Language.Japanese.IsRightToLeft);
        }

        [Test]
        public void IsCurrentLanguageRightToLeft_FollowsSwitch()
        {
            var handler = Track(CreateBatchProbe(new[] { English, Chinese, Language.Arabic },
                ("ui.title", new[] { "Title", "标题", "عنوان" })));

            handler.ChangeLanguage(Language.Arabic);
            Assert.IsTrue(handler.IsCurrentLanguageRightToLeft);

            handler.ChangeLanguage(Chinese);
            Assert.IsFalse(handler.IsCurrentLanguageRightToLeft);
        }

        #endregion

        #region 探针处理器 [PROBE HANDLERS]

        // 缓解口径（三条禁令 #1）：以下替身均派生框架基类但**不带 [Serializable]** 且 internal——
        // [Serializable] 不被继承，SerializeReference 的 Inspector 下拉只收录带该特性的派生，
        // 替身因此不进生产资产下拉（与 Save 侧 FakeCloudKvStore 同口径，裁定见 Testing.md）。

        /// <summary>
        /// 异步取列探针：列请求可被闸门拦住在途，用来观察「装载在途」的各项降级。
        /// </summary>
        internal sealed class AsyncProbeHandler : L10nProbeHandler
        {
            public UniTaskCompletionSource<Dictionary<string, string>> Gate;
            public int AsyncLoadCallCount;

            protected override async UniTask<Dictionary<string, string>> LoadLanguageColumnAsync(string languageCode)
            {
                AsyncLoadCallCount++;
                if (Gate != null) return await Gate.Task;

                return LoadLanguageColumn(languageCode);
            }
        }

        /// <summary>
        /// 按语言取列探针：语言头与各列分开描述，记录每列被请求的次数。
        /// </summary>
        internal sealed class PerLanguageProbeHandler : LocalizationBackend
        {
            public readonly List<Language> Header = new List<Language>();
            public readonly Dictionary<string, Dictionary<string, string>> Columns = new Dictionary<string, Dictionary<string, string>>();
            public readonly List<string> LoadedColumnCodes = new List<string>();

            /// <summary>非空即在取列时抛出。</summary>
            public Exception ThrowOnColumn;

            protected override IReadOnlyList<string> LoadLanguageCodes()
            {
                var codes = new string[Header.Count];
                for (var i = 0; i < codes.Length; i++) codes[i] = Header[i].Code;
                return codes;
            }

            protected override Dictionary<string, string> LoadLanguageColumn(string languageCode)
            {
                LoadedColumnCodes.Add(languageCode);
                if (ThrowOnColumn != null) throw ThrowOnColumn;
                return Columns.TryGetValue(languageCode, out var column) ? column : null;
            }
        }

        #endregion
    }
}
