using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.ConfigTable;
using Moirai.Atropos.Localization;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using static Moirai.Atropos.LogSink;

namespace Service.Localization
{
    /// <summary>
    /// 本地化后端（<see cref="LocalizationBackend"/> 及其引擎）行为测试：首启语言可解析性、首查询取译、缺译即露 key、重注入与事件时序、格式化异常隔离、装载失败闸门与重试节流。
    /// </summary>
    /// <remarks>
    /// 后端级用例直接构造桩数据源（与 <c>DefaultProcedureHandlerTests</c> 同约定），不碰 <see cref="LocalizationService"/> <br />
    /// 的静态 Handler——那是跨用例状态， <br />
    /// 写脏会让 <c>ServiceContractTests</c> 的降级断言按执行顺序随机失败。 <br />
    /// 首启语言由检测链决定、机器相关：探针经 <see cref="L10nProbeHandler.PinnedTo"/> 钉住偏好，读数因此与机器、存档无关； <br />
    /// 失败路径的日志内容断言经 <see cref="Moirai.Atropos.LogUtility.onMessageLogged"/> 捕获（与后端无关）；UTF 消噪经 <c>UtfLogExpect</c> 统一声明。
    /// </remarks>
    [TestFixture]
    public sealed class LocalizationBackendTests
    {
        private static readonly Language English = Language.English;
        private static readonly Language Chinese = Language.ChineseSimplified;
        private static readonly Language Japanese = Language.Japanese;

        private L10nProbeHandler _handler;
        private List<(ELogLevel, string)> _logs;
        private Action<ELogLevel, string, Exception> _logCallback;

        [SetUp]
        public void SetUp()
        {
            // 探针的首启语言由夹具钉在批内首列的英语，读数因此与机器、存档无关
            _handler = new L10nProbeHandler().PinnedTo(English);
            ((IServiceLifecycle)_handler).Initialize();

            _logs = new List<(ELogLevel, string)>();
            _logCallback = (level, message, _) => _logs.Add((level, message));
            LogUtility.onMessageLogged += _logCallback;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= _logCallback;
            ((IServiceLifecycle)_handler)?.Destroy();
            _handler = null;
        }

        /// <summary>
        /// 断言捕获到正文含指定片段的某级别日志（内容断言通道，与后端无关）。
        /// </summary>
        private void AssertLogCaptured(ELogLevel level, string fragment)
        {
            for (int i = 0; i < _logs.Count; i++)
            {
                if (_logs[i].Item1 == level && _logs[i].Item2.Contains(fragment, StringComparison.Ordinal))
                {
                    return;
                }
            }

            Assert.Fail($"未捕获到包含「{fragment}」的 {level} 日志（本用例共捕获 {_logs.Count} 条）");
        }

        /// <summary>
        /// 装载英/中两列词条；<c>null</c> 表示该列缺译。
        /// </summary>
        private void LoadStrings(string key, string english, string chinese)
        {
            _handler.Languages = new List<Language> { English, Chinese };
            _handler.Strings = new Dictionary<string, List<string>>
            {
                [key] = new List<string> { english, chinese },
            };
        }

        /// <summary>
        /// 取一个必定与当前不同的已加载语言——首启语言由钉住的偏好决定，用例仍不硬编码。
        /// </summary>
        private Language OtherLoadedLanguage()
        {
            _ = _handler.EntryCount;
            return _handler.CurrentLanguage == English ? Chinese : English;
        }

        #region 首启与首查询 [BOOTSTRAP]

        [Test]
        public void InitialLanguage_IsAlwaysPresentInLoadedLanguages()
        {
            // 检测链给出的语言完全可能没进这批词条（中文系统跑只出英日的包）。
            // 此时必须兜到语言表首项，而不是把当前语言停在表外——那会让每一条查询都露 key
            _handler.Languages = new List<Language> { English, Japanese };
            _handler.Strings = new Dictionary<string, List<string>>
            {
                ["ui.title"] = new List<string> { "Title", "タイトル" },
            };

            Assert.GreaterOrEqual(_handler.CurrentLanguageIndex, 0);
            Assert.AreEqual(_handler.CurrentLanguage, _handler.LoadedLanguages[_handler.CurrentLanguageIndex]);
            Assert.AreNotEqual("ui.title", _handler.GetTextFromId("ui.title"));
        }

        [Test]
        public void InitialLanguage_NotShipped_FallsBackToDefaultThenFirstColumn()
        {
            // 钉住的语言没随包发行：先落默认语言（英语）；默认语言也没发行才落语言头首项——两级兜底都不让当前语言停在表外
            var withDefault = new L10nProbeHandler
            {
                Languages = new List<Language> { Japanese, English },
                Strings = new Dictionary<string, List<string>>
                {
                    ["ui.title"] = new List<string> { "タイトル", "Title" },
                },
            }.PinnedTo(Chinese);
            Assert.AreEqual("Title", withDefault.GetTextFromId("ui.title"), "第一级：默认语言在批内");
            Assert.AreEqual(English, withDefault.CurrentLanguage);

            var firstColumn = new L10nProbeHandler
            {
                Languages = new List<Language> { Japanese, Chinese },
                Strings = new Dictionary<string, List<string>>
                {
                    ["ui.title"] = new List<string> { "タイトル", "标题" },
                },
            }.PinnedTo(English);
            Assert.AreEqual("タイトル", firstColumn.GetTextFromId("ui.title"), "第二级：默认语言不在批内时落首项");
            Assert.AreEqual(Japanese, firstColumn.CurrentLanguage);
        }

        [Test]
        public void CustomLanguage_SavedPreference_ResolvesToTheShippedColumn()
        {
            // 表里发行的自定义语言不在内置语言表里：存档记下的 Code 只能在语言头里认回来，否则用户的选择下次启动就丢了
            var klingon = new Language("tlh", "tlh");
            _handler.Languages = new List<Language> { English, klingon };
            _handler.Strings = new Dictionary<string, List<string>>
            {
                ["ui.title"] = new List<string> { "Title", "Qapla'" },
            };
            _handler.Engine.ApplyPreference("tlh", "SavedSetting");

            // 语言头就位后才谈得上按语言头认身份：先触发装载再读
            Assert.AreEqual("Qapla'", _handler.GetTextFromId("ui.title"));
            Assert.AreEqual(klingon, _handler.CurrentLanguage);
            Assert.AreEqual(1, _handler.CurrentLanguageIndex);
        }

        [Test]
        public void FirstQuery_ReturnsTranslationInsteadOfKey()
        {
            // 回归：当前语言在数据加载之内才解析，而实参在加载前就求值成了 null，首查询会露 key
            LoadStrings("ui.title", "Title", "标题");
            var text = _handler.GetTextFromId("ui.title");

            // 首启落在哪一门由检测链与存档决定，这里不假定：取到的须是本批译文而不是 key
            var expected = _handler.CurrentLanguage == Chinese ? "标题" : "Title";
            Assert.AreEqual(expected, text);
            Assert.AreNotEqual("ui.title", text);
            Assert.AreEqual(1, _handler.LoadCallCount, "语言自报只应读一次");
            Assert.AreEqual(1, _handler.ColumnLoadCount, "首查询只装当前语言一列");
        }

        #endregion

        #region 缺译即露 key [MISSING TRANSLATION EXPOSES KEY]

        [Test]
        public void MissingTranslation_ExposesKeyInsteadOfAnotherLanguage()
        {
            LoadStrings("ui.title", "Title", null);
            _handler.ChangeLanguage(Chinese);

            // 中文列留空即缺译，不借英文顶上
            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));
        }

        #endregion

        #region 待决语言意图 [PENDING INTENT]

        [Test]
        public void ChangeLanguage_BeforeDataReady_AppliesIntentOnceLoaded()
        {
            // 启动早期（表未就绪）切语言不得被静默吞掉：数据加载成功时应落在意图语言，而非检测链默认。
            var intent = Chinese;

            // 桩数据源保持全空（无任何语言自报）→ 未就绪语义
            UtfLogExpect.Error();
            UtfLogExpect.Error();
            _handler.ChangeLanguage(intent);

            LoadStrings("ui.title", "Title", "标题");
            _ = _handler.EntryCount; // 触发加载

            Assert.AreEqual(intent, _handler.CurrentLanguage, "数据就绪后优先应用待应用意图");
            Assert.AreEqual("标题", _handler.GetTextFromId("ui.title"));
            AssertLogCaptured(ELogLevel.Error, "generate config first");
            AssertLogCaptured(ELogLevel.Error, "No language available");
        }

        [Test]
        public void ChangeLanguage_ByString_UsesIdentityResolutionAndWarnsOnceForUnavailable()
        {
            // 已识别但未随包发行的语言：告警一次且不破坏当前语言；
            // 不再经全局注册表把 "ja" 静默落成默认英语
            LoadStrings("ui.title", "Title", "标题");
            _ = _handler.EntryCount; // 先完成加载，后续不再走首启解析
            var before = _handler.CurrentLanguage;
            UtfLogExpect.Warning();

            _handler.ChangeLanguage("ja");
            _handler.ChangeLanguage("ja");

            Assert.AreEqual(before, _handler.CurrentLanguage);
            AssertLogCaptured(ELogLevel.Warning, "Japanese is not available");
        }

        #endregion

        #region 标记替换引擎 [MARKER ENGINE]

        private static string ProbeResolve(ReadOnlySpan<char> id)
        {
            if (id.SequenceEqual("title")) return "标题";
            if (id.SequenceEqual("name") || id.SequenceEqual("NAME")) return "名字"; // ID 大小写保留：解析方仍按原始大小写匹配
            if (id.SequenceEqual("empty")) return "";
            return null;
        }

        [Test]
        public void LocalizeCore_ReplacesMarkersAcrossFamiliesAndCase()
        {
            var result = LocalizationMarker.Replace("A {l10n:title} B {i18n:NAME} C {G11n:title} D", ProbeResolve);
            Assert.AreEqual("A 标题 B 名字 C 标题 D", result);
        }

        [Test]
        public void LocalizeCore_MixedResolvedAndUnknown_KeepsUnresolvedVerbatim()
        {
            // 部分替换时，未解析标记必须按原文带回，不得被吃掉或提前截断
            var result = LocalizationMarker.Replace("{l10n:missing} A {l10n:title} B {i18n:nope}", ProbeResolve);
            Assert.AreEqual("{l10n:missing} A 标题 B {i18n:nope}", result);
        }

        #endregion

        #region 切换语义 [LANGUAGE SWITCH]

        [Test]
        public void OnLanguageChanged_FiresAfterLocalizersReinjected()
        {
            LoadStrings("ui.title", "Title", "标题");
            var container = new GameObject(nameof(OnLanguageChanged_FiresAfterLocalizersReinjected));
            var localizer = container.AddComponent<L10nProbeLocalizer>();

            try
            {
                var target = OtherLoadedLanguage();
                var expected = target == English ? "Title" : "标题";
                var order = new List<string>();
                localizer.OnLocalized = () => order.Add($"Localize:{_handler.GetTextFromId("ui.title")}");
                _handler.AddLocalizer(localizer);
                _handler.onLanguageChanged += language => order.Add($"Event:{_handler.GetTextFromId("ui.title")}");

                _handler.ChangeLanguage(target);

                // 订阅者在回调里取文本必须已是新语言，且本地化器先于事件重注入完成
                CollectionAssert.AreEqual(new[] { $"Localize:{expected}", $"Event:{expected}" }, order);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(container);
            }
        }

        #endregion

        #region 查询兜底 [QUERY SAFETY]

        [Test]
        public void FormatMismatch_ReturnsRawTextAndDoesNotThrow()
        {
            // 一条文案写坏占位符，不该把整块界面的查询抛出去
            LoadStrings("ui.price", "Price: {0} and {1}", null);
            _handler.ChangeLanguage(English);
            UtfLogExpect.Error();

            Assert.AreEqual("Price: {0} and {1}", _handler.GetTextFromId("ui.price", 10));
            AssertLogCaptured(ELogLevel.Error, "invalid placeholders for 1 argument");
        }

        [Test]
        public void DataNotReady_RetryIsThrottledToOneAttemptPerInterval()
        {
            // 运行期默认 1 秒节流：数据未就绪期间每个本地化器、每条查询都在重试，不节流就是逐帧打数据源
            ((IServiceLifecycle)_handler).Destroy();
            var throttled = new L10nProbeHandler();
            throttled.Engine.RetryIntervalSeconds = 60f;
            ((IServiceLifecycle)throttled).Initialize();
            _handler = throttled;
            UtfLogExpect.Error();

            Assert.AreEqual("ui.title", throttled.GetTextFromId("ui.title"));
            Assert.AreEqual("ui.title", throttled.GetTextFromId("ui.title"));
            Assert.AreEqual("ui.title", throttled.GetTextFromId("ui.title"));

            Assert.AreEqual(1, throttled.LoadCallCount, "间隔内的查询不得再打数据源");
            Assert.AreEqual(0, throttled.ColumnLoadCount);
            Assert.IsFalse(throttled.IsDataLoaded);
        }

        [Test]
        public void DataSourceThrows_ReportsCauseInsteadOfMissingConfig()
        {
            // 读表抛异常≠没生成配置：兜底语会把排查方向整个带偏
            _handler.ThrowOnLoad = new InvalidOperationException("table read failed");
            // 只声明一条：既锁住真因可见，也锁住"不随每次查询重播异常"——多落一条按意外日志判负
            UtfLogExpect.Error();

            var attempts = _handler.LoadCallCount;
            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));
            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));
            Assert.GreaterOrEqual(_handler.LoadCallCount - attempts, 2, "取数失败不置已加载标记，每次查询继续重试");
            AssertLogCaptured(ELogLevel.Error, "table read failed");
        }

        [Test]
        public void Diagnostics_ReflectLoadedData()
        {
            LoadStrings("ui.title", "Title", "标题");

            // 列模型只常驻已装载的列：首载只有当前语言一列
            Assert.AreEqual(1, _handler.EntryCount);
            Assert.AreEqual(2, _handler.LanguageCount);
            Assert.AreEqual(1, _handler.LoadedColumnCount);
            Assert.AreEqual((_handler.CurrentLanguage == Chinese ? "标题" : "Title").Length, _handler.ResidentChars);

            _handler.ChangeLanguage(OtherLoadedLanguage());

            Assert.AreEqual(2, _handler.LoadedColumnCount);
            Assert.AreEqual("Title".Length + "标题".Length, _handler.ResidentChars, "两列都装载后合计");
        }

        #endregion

        #region 词条存储 [TEXT STORE]

        #endregion

        #region 播放态预览解析 [PLAY-MODE PREVIEW]

        #endregion

        #region 配置表数据源 [CONFIG TABLE SOURCE]

        #endregion

        #region 加载失败闸门 [LOAD FAILURE GATES]

        #endregion

        #region 数据重载 [RELOAD]

        [Test]
        public void ReloadTexts_WhenSourceBroken_KeepsPreviousSnapshot()
        {
            LoadStrings("ui.title", "Title", "标题");
            _handler.ChangeLanguage(English);

            _handler.ThrowOnLoad = new InvalidOperationException("probe hotfix corrupted");
            // 自报抛出经格式参数路径落 Error 通道
            UtfLogExpect.Error();
            _handler.ReloadTexts();

            Assert.AreEqual("Title", _handler.GetTextFromId("ui.title"), "重载失败必须保留上一份可用快照");
            Assert.AreEqual(English, _handler.CurrentLanguage);
            AssertLogCaptured(ELogLevel.Error, "probe hotfix corrupted");
        }

        #endregion

        #region 外观注册挂起 [FACADE PENDING]

        // 外观静态状态跨用例共享：经生成的 Internal_PeekHandler / Internal_UseHandler 快照与复位，
        // 保证 ServiceContractTests 的降级断言不受执行顺序影响

        private int CountRegistrationOf(LocalizerBase localizer) => _handler.Engine.IsRegistered(localizer) ? 1 : 0;

        [Test]
        public void AddLocalizer_BeforeHandlerReady_PendsAndReplaysOnce()
        {
            // 场景物体的 Awake 可能早于世界初始化：注册先挂起，就绪后回放且仅回放一次
            var original = LocalizationService.Internal_UseHandler(null);
            var container = new GameObject(nameof(AddLocalizer_BeforeHandlerReady_PendsAndReplaysOnce));
            var localizer = container.AddComponent<L10nProbeLocalizer>();

            try
            {
                // 服务未就绪时访问器不可用：挂起队列经注册描述符的内部入口进入（本地化器自身注册路径）
                LocalizationService.AddLocalizer(localizer);
                LocalizationService.AddLocalizer(localizer); // 重复注册不得重复入队

                LocalizationService.Internal_UseHandler(_handler);
                LocalizationService.Internal_ReplayPendingLocalizers();

                Assert.AreEqual(1, CountRegistrationOf(localizer), "挂起注册应回放一次且仅一次");
            }
            finally
            {
                LocalizationService.Internal_UseHandler(original);
                _handler.RemoveLocalizer(localizer);
                UnityEngine.Object.DestroyImmediate(container);
            }
        }

        #endregion

        #region 语言解析 [LANGUAGE RESOLUTION]

        #endregion
    }

    /// <summary>
    /// 桩本地化器——记录重注入次序，可切换为抛异常。文件级类型：<c>AddComponent</c> 不接受嵌套类型。
    /// </summary>
    internal sealed class L10nProbeLocalizer : LocalizerBase
    {
        public Action OnLocalized;
        public int LocalizeCount;
        public bool ThrowOnLocalize;

        protected override void Prepare()
        {
        }

        protected override void Localize()
        {
            LocalizeCount++;
            if (ThrowOnLocalize) throw new InvalidOperationException("probe localizer failed");
            OnLocalized?.Invoke();
        }
    }

    /// <summary>
    /// 桩本地化数据源：用例以整批形态（语言序列 + 每键一行）描述数据，取数口按语言码切出单列。
    /// </summary>
    // 缓解口径（三条禁令 #1）：派生框架基类但不带 [Serializable] 且 internal——[Serializable] 不被
    // 继承，SerializeReference 的 Inspector 下拉只收录带该特性的派生，替身不进生产资产下拉。
    internal class L10nProbeHandler : LocalizationBackend
    {
        public List<Language> Languages = new List<Language>();
        public Dictionary<string, List<string>> Strings = new Dictionary<string, List<string>>();

        /// <summary>语言自报被读取的次数（≈ 旧「整批加载次数」）。</summary>
        public int LoadCallCount;

        /// <summary>单列被请求的次数。</summary>
        public int ColumnLoadCount;

        /// <summary>列取不到（返回 null）的语言码，用于走「目标列缺失」的回路。</summary>
        public readonly HashSet<string> BrokenColumns = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>非空即在取数时抛出，用于走数据源失败的回路。</summary>
        public Exception ThrowOnLoad;

        /// <summary>钉住首启语言并关掉重试节流：用例里的连续查询要立刻重试（运行期默认 1 秒）。</summary>
        internal L10nProbeHandler PinnedTo(Language language)
        {
            Engine.ApplyPreference(language.Code, "EditorSetting");
            Engine.RetryIntervalSeconds = 0f;
            return this;
        }

        /// <summary>已装载的列数。</summary>
        internal int LoadedColumnCount
        {
            get
            {
                var count = 0;
                for (var i = 0; i < Engine.LoadedLanguages.Count; i++)
                {
                    if (!Engine.IsColumnLoaded(i)) continue;
                    count++;
                }

                return count;
            }
        }

        protected override IReadOnlyList<string> LoadLanguageCodes()
        {
            LoadCallCount++;
            if (ThrowOnLoad != null) throw ThrowOnLoad;

            var codes = new string[Languages.Count];
            for (var i = 0; i < codes.Length; i++) codes[i] = Languages[i].Code;
            return codes;
        }

        protected override Dictionary<string, string> LoadLanguageColumn(string languageCode)
        {
            ColumnLoadCount++;
            if (ThrowOnLoad != null) throw ThrowOnLoad;
            if (BrokenColumns.Contains(languageCode)) return null;

            var index = -1;
            for (var i = 0; i < Languages.Count; i++)
            {
                if (Languages[i].Code == languageCode)
                {
                    index = i;
                    break;
                }
            }

            if (index < 0) return null;

            var column = new Dictionary<string, string>();
            foreach (var row in Strings)
            {
                var cells = row.Value;
                column[row.Key] = cells != null && index < cells.Count ? cells[index] : null;
            }

            return column;
        }
    }
}
