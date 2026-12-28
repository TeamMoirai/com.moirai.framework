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
        public void CustomLanguage_CanBeSelectedByCode()
        {
            var klingon = new Language("tlh", "tlh");
            _handler.Languages = new List<Language> { English, klingon };
            _handler.Strings = new Dictionary<string, List<string>>
            {
                ["ui.title"] = new List<string> { "Title", "Qapla'" },
            };
            _ = _handler.GetTextFromId("ui.title");

            _handler.ChangeLanguage("tlh");

            Assert.AreEqual("Qapla'", _handler.GetTextFromId("ui.title"));
            Assert.AreEqual(klingon, _handler.CurrentLanguage);
        }

        [Test]
        public void PinnedPreference_SurvivesReset_WithItsSource()
        {
            // 钉住的偏好跨复位保留，来路标记得一起留：否则复位后诊断读数报的是重新检测出来的来路
            _handler.Engine.ApplyPreference("tlh", "SavedSetting");

            _handler.Engine.Reset();

            Assert.AreEqual("SavedSetting", _handler.Engine.PreferredSource, "钉住的来路不随复位丢失");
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

        [Test]
        public void NullLanguage_MeansCurrentLanguage()
        {
            LoadStrings("ui.title", "Title", "标题");
            var target = OtherLoadedLanguage();
            _handler.ChangeLanguage(target);

            var expected = target == English ? "Title" : "标题";
            Assert.AreEqual(expected, _handler.Engine.PeekText("ui.title", null));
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

        [Test]
        public void WhitespaceTranslation_CountsAsMissing()
        {
            LoadStrings("ui.title", "Title", "   ");
            _handler.ChangeLanguage(Chinese);

            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));
        }

        [Test]
        public void AllLanguagesMissing_ReturnsKey()
        {
            LoadStrings("ui.title", null, "");

            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));
        }

        [Test]
        public void EntryOfAnotherLanguage_StillResolvesAfterSwitching()
        {
            // 露 key 不等于数据丢了：切到那门语言仍取得到它自己的译文
            LoadStrings("ui.title", "Title", null);
            _handler.ChangeLanguage(Chinese);
            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));

            _handler.ChangeLanguage(English);
            Assert.AreEqual("Title", _handler.GetTextFromId("ui.title"));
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
        public void PendingIntent_NotShipped_FallsBackToTheDetectedLanguage()
        {
            // 意图记下时数据未就绪；就绪后意图语言已不在语言头里：退回检测链给的语言，并说明意图落空
            UtfLogExpect.Error();
            UtfLogExpect.Error();
            UtfLogExpect.Warning();
            _handler.ChangeLanguage(Japanese);

            LoadStrings("ui.title", "Title", "标题");

            Assert.AreEqual("Title", _handler.GetTextFromId("ui.title"));
            Assert.AreEqual(English, _handler.CurrentLanguage);
            AssertLogCaptured(ELogLevel.Warning, "Japanese is not available");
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

        [Test]
        public void ChangeLanguage_AllThreeOverloads_ResolveThePreferenceThemselves()
        {
            // 引擎在每次语言操作前自己走一遍检测链：三个重载齐一，不靠调用方交接
            // （交接点漏一处不会编译报错，只会表现为「语言选错且没人报错」）
            ((IServiceLifecycle)_handler).Destroy();
            var fresh = new L10nProbeHandler(); // 未钉住：读数只能来自引擎自己的检测链
            ((IServiceLifecycle)fresh).Initialize();
            _handler = fresh;

            // 空数据源：装载失败（generate config first）＋ 无语言可用（No language available）各报一次，之后被闸门吞掉；
            // 下标重载在语言头为空时另报一次下标越界
            UtfLogExpect.Error();
            UtfLogExpect.Error();
            UtfLogExpect.Error();

            fresh.ChangeLanguage(English);
            Assert.IsNotNull(fresh.Engine.PreferredSource, "枚举重载切语言前必须先解析检测链读数");

            fresh.ChangeLanguage(English.Code);
            Assert.IsNotNull(fresh.Engine.PreferredSource, "string 重载与枚举重载齐一");

            fresh.ChangeLanguage(0);
            Assert.IsNotNull(fresh.Engine.PreferredSource, "下标重载与枚举重载齐一");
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
        public void LocalizeCore_NoMarker_ReturnsSameInstanceWithoutAlloc()
        {
            var input = "plain text without markers";
            Assert.AreSame(input, LocalizationMarker.Replace(input, ProbeResolve));
        }

        [Test]
        public void LocalizeCore_ReplacesMarkersAcrossFamiliesAndCase()
        {
            var result = LocalizationMarker.Replace("A {l10n:title} B {i18n:NAME} C {G11n:title} D", ProbeResolve);
            Assert.AreEqual("A 标题 B 名字 C 标题 D", result);
        }

        [Test]
        public void LocalizeCore_UnknownMarker_StaysVerbatim()
        {
            var input = "X {l10n:missing} Y";
            Assert.AreSame(input, LocalizationMarker.Replace(input, ProbeResolve), "未解析标记原样保留且直返原串");
        }

        [Test]
        public void LocalizeCore_MixedResolvedAndUnknown_KeepsUnresolvedVerbatim()
        {
            // 部分替换时，未解析标记必须按原文带回，不得被吃掉或提前截断
            var result = LocalizationMarker.Replace("{l10n:missing} A {l10n:title} B {i18n:nope}", ProbeResolve);
            Assert.AreEqual("{l10n:missing} A 标题 B {i18n:nope}", result);
        }

        [Test]
        public void LocalizeCore_TrimsIdWhitespace()
        {
            var result = LocalizationMarker.Replace("{l10n:  title  }", ProbeResolve);
            Assert.AreEqual("标题", result);
        }

        [Test]
        public void LocalizeCore_UnterminatedMarker_StaysVerbatim()
        {
            var input = "a {l10n:title b";
            Assert.AreSame(input, LocalizationMarker.Replace(input, ProbeResolve));
        }

        [Test]
        public void LocalizeCore_DuplicateMarkers_BothReplacedOnce()
        {
            var result = LocalizationMarker.Replace("{l10n:title} and {l10n:title}", ProbeResolve);
            Assert.AreEqual("标题 and 标题", result);
        }

        [Test]
        public void LocalizeCore_EmptyTranslation_ReplacesWithEmpty()
        {
            // 译文为空字符串是合法解析结果（与"未解析"不同），标记位应被抹掉
            var result = LocalizationMarker.Replace("[{l10n:empty}]", ProbeResolve);
            Assert.AreEqual("[]", result);
        }

        [Test]
        public void ResolveRaw_CurrentLanguage_UsesCachedIndex()
        {
            // 快路径：当前语言查询按缓存的列下标取值（行为等价由全夹具锁，这里钉死快路径结果）
            LoadStrings("ui.title", "Title", "标题");
            var target = OtherLoadedLanguage();
            _handler.ChangeLanguage(target);

            var expected = target == English ? "Title" : "标题";
            Assert.AreEqual(expected, _handler.GetTextFromId("ui.title"));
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

        [Test]
        public void ReentrantChangeLanguage_IsIgnored()
        {
            LoadStrings("ui.title", "Title", "标题");
            // 先把首启那一轮切换走完再挂探针，否则注入计数里混着首启那次
            var from = OtherLoadedLanguage() == English ? Chinese : English;
            var container = new GameObject(nameof(ReentrantChangeLanguage_IsIgnored));
            var localizer = container.AddComponent<L10nProbeLocalizer>();

            try
            {
                _handler.AddLocalizer(localizer);
                var nested = true;
                localizer.OnLocalized = () =>
                {
                    if (!nested) return;
                    nested = false;
                    // 注入回调里再切语言会让快照与事件顺序失效，必须拦下而不是递归
                    _handler.ChangeLanguage(from);
                };
                var eventCount = 0;
                _handler.onLanguageChanged += _ => eventCount++;
                UtfLogExpect.Error();

                _handler.ChangeLanguage(OtherLoadedLanguage());

                Assert.AreEqual(1, localizer.LocalizeCount, "嵌套切换不得引发第二次重注入");
                Assert.AreEqual(1, eventCount);
                AssertLogCaptured(ELogLevel.Error, "another language switch is already in progress");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(container);
            }
        }

        [Test]
        public void FailingLocalizer_DoesNotBlockOthersOrTheEvent()
        {
            LoadStrings("ui.title", "Title", "标题");
            var target = OtherLoadedLanguage();
            var container = new GameObject(nameof(FailingLocalizer_DoesNotBlockOthersOrTheEvent));
            var broken = container.AddComponent<L10nProbeLocalizer>();
            var healthy = container.AddComponent<L10nProbeLocalizer>();

            try
            {
                broken.ThrowOnLocalize = true;
                _handler.AddLocalizer(broken);
                _handler.AddLocalizer(healthy);
                var eventFired = false;
                _handler.onLanguageChanged += _ => eventFired = true;
                UtfLogExpect.ErrorWithException("probe localizer failed");

                _handler.ChangeLanguage(target);

                Assert.AreEqual(1, healthy.LocalizeCount, "单个本地化器抛异常不得影响其余");
                Assert.IsTrue(eventFired);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(container);
            }
        }

        [Test]
        public void ChangeLanguage_UnregisteredLanguage_KeepsCurrent()
        {
            LoadStrings("ui.title", "Title", "标题");
            _handler.ChangeLanguage(OtherLoadedLanguage());
            var before = _handler.CurrentLanguage;

            _handler.ChangeLanguage(Japanese);

            Assert.AreEqual(before, _handler.CurrentLanguage);
        }

        [Test]
        public void ChangeLanguage_ByIndex_OutOfRange_IsReportedAndIgnored()
        {
            LoadStrings("ui.title", "Title", "标题");
            var before = _handler.CurrentLanguage;
            UtfLogExpect.Error();

            _handler.ChangeLanguage(5);

            Assert.AreEqual(before, _handler.CurrentLanguage);
            AssertLogCaptured(ELogLevel.Error, "out of range");
        }

        [Test]
        public void ChangeLanguage_SameAsCurrent_IsNotAccepted()
        {
            // 重复选当前语言：没有发生切换，门面也就不会把它当作用户选择落存档
            LoadStrings("ui.title", "Title", "标题");
            var current = _handler.CurrentLanguage;

            _handler.ChangeLanguage(current);

            Assert.IsNull(_handler.Engine.LastAcceptedLanguage, "同语言早退不记受理结果");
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
        public void FormatWithMatchingArguments_Succeeds()
        {
            LoadStrings("ui.price", "Price: {0}", null);
            _handler.ChangeLanguage(English);

            Assert.AreEqual("Price: 42", _handler.GetTextFromId("ui.price", 42));
        }

        [Test]
        public void GetTextFromId_WithArguments_CurrentLanguageMissing_ExposesKey()
        {
            LoadStrings("fmt.a", "A:{0}", null);
            _handler.ChangeLanguage(Chinese);

            Assert.AreEqual("fmt.a", _handler.GetTextFromId("fmt.a", 7), "当前语言缺译时带参调用同样露 key");
        }

        [Test]
        public void MissingKey_ReturnsKey()
        {
            LoadStrings("ui.title", "Title", "标题");

            Assert.AreEqual("nope", _handler.GetTextFromId("nope"));
            Assert.IsFalse(_handler.Has("nope"));
            Assert.IsTrue(_handler.Has("ui.title"));
        }

        [Test]
        public void DataNotReady_ReturnsKeyWithoutFailing()
        {
            // 未转表要报一次 Error 让用户知道为什么全是 key；"只打一次"由这一条声明锁住
            UtfLogExpect.Error();

            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));
            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));
            Assert.AreEqual(0, _handler.EntryCount);
            Assert.AreEqual(-1, _handler.CurrentLanguageIndex);
            Assert.GreaterOrEqual(_handler.LoadCallCount, 1);
            AssertLogCaptured(ELogLevel.Error, "generate config first");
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
        public void ExplicitSwitch_ColumnLoadFailure_IsReportedEvenAfterAnEarlierLazyFailure()
        {
            // 懒装载的首列取不到（报一次）之后，用户显式切到另一门同样取不到的语言：这次失败必须报出来
            _handler.Languages = new List<Language> { English, Chinese };
            _handler.Strings = new Dictionary<string, List<string>>
            {
                ["ui.title"] = new List<string> { "Title", "标题" },
            };
            _handler.BrokenColumns.Add(English.Code);
            _handler.BrokenColumns.Add(Chinese.Code);
            UtfLogExpect.Error();
            UtfLogExpect.Error();

            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));
            _handler.ChangeLanguage(Chinese);

            AssertLogCaptured(ELogLevel.Error, "Failed to load localized column for English");
            AssertLogCaptured(ELogLevel.Error, "Failed to load localized column for ChineseSimplified");
        }

        [Test]
        public void Shutdown_ResetsLoadedState()
        {
            LoadStrings("ui.title", "Title", "标题");
            Assert.AreEqual(1, _handler.EntryCount);

            ((IServiceLifecycle)_handler).Destroy();
            // 懒加载会重新向数据源取数，只有数据源同时空掉才观察得到运行时状态是否被复位
            _handler.Languages = new List<Language>();
            _handler.Strings = new Dictionary<string, List<string>>();
            UtfLogExpect.Error();

            Assert.AreEqual(0, _handler.EntryCount);
            Assert.AreEqual(-1, _handler.CurrentLanguageIndex);
            Assert.AreEqual(0, _handler.ResidentChars);
            AssertLogCaptured(ELogLevel.Error, "generate config first");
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

        [Test]
        public void TextStore_ResolveDistinguishesUnloadedBlankAndMissing()
        {
            var store = new LocalizationTextStore();
            store.Begin(new[] { English, Chinese });
            Assert.IsNull(store.Resolve("k", 0), "未装载的列给 null");
            Assert.IsFalse(store.IsColumnLoaded(0));

            store.ApplyColumn(0, new Dictionary<string, string> { ["k"] = "Title", ["blank"] = "   " });
            Assert.AreEqual("Title", store.Resolve("k", 0));
            Assert.IsNull(store.Resolve("blank", 0), "空白格不进查找表");
            Assert.IsNull(store.Resolve("absent", 0));
            Assert.IsTrue(store.HasKey("blank"), "留空的 key 仍在列里");
            Assert.IsFalse(store.HasKey("absent"));
            Assert.AreEqual(2, store.GetEntryCount(), "词条数含留空格");
            Assert.AreEqual("Title".Length, store.ResidentChars, "空白格不计入常驻字符");
        }

        [Test]
        public void TextStore_SwappingTheHeaderDropsLoadedColumns()
        {
            var store = new LocalizationTextStore();
            store.Begin(new[] { English });
            store.ApplyColumn(0, new Dictionary<string, string> { ["k"] = "T" });
            Assert.AreEqual("T", store.Resolve("k", 0));

            store.Begin(new[] { Chinese, English });

            Assert.AreEqual(0, store.ResidentChars);
            Assert.IsNull(store.Resolve("k", 1), "换语言头后旧列全部失效");
            Assert.AreEqual(1, store.IndexOf(English), "下标跟随新语言头");
        }

        [Test]
        public void TextStore_NullColumn_IsLoadedAndEmpty()
        {
            // 存储层把显式换入的 null 列当作空列：引擎已在换入前把 null 当未就绪拦下，这里只锁存储层自己的口径
            var store = new LocalizationTextStore();
            store.Begin(new[] { English });

            store.ApplyColumn(0, null);

            Assert.IsTrue(store.IsColumnLoaded(0));
            Assert.AreEqual(0, store.GetEntryCount());
        }

        [Test]
        public void TextStore_ReapplyingAColumn_ReplacesItsResidentChars()
        {
            var store = new LocalizationTextStore();
            store.Begin(new[] { English });
            store.ApplyColumn(0, new Dictionary<string, string> { ["k"] = "Title" });
            store.ApplyColumn(0, new Dictionary<string, string> { ["k"] = "Hi" });

            Assert.AreEqual("Hi".Length, store.ResidentChars, "同一列重复换入只算最新一列");
        }

        [Test]
        public void TextStore_LanguageHeader_IsReadOnlyThroughTheView()
        {
            var store = new LocalizationTextStore();
            store.Begin(new[] { English, Chinese });

            Assert.AreEqual(2, store.Languages.Count);
            Assert.IsFalse(store.Languages is Language[], "语言头经只读视图交出，调用方无法强转回数组改写表头");
        }

        #endregion

        #region 播放态预览解析 [PLAY-MODE PREVIEW]

        [Test]
        public void EnginePreview_NotLoaded_ClassifiesAsUnavailable()
        {
            // 列取不到：首载失败之后数据仍未就绪。预览解析只读已装载的数据，不得把这种状态报成「没这条」
            LoadStrings("ui.title", "Title", "标题");
            _handler.BrokenColumns.Add(English.Code);
            UtfLogExpect.Error(); // 首载失败只报一次
            _ = _handler.EntryCount; // 触发一次失败的首载

            string text = null;
            Language language = null;
            var status = LocalizationService.ResolveFromEngine(_handler.Engine, "ui.title", ref text, ref language);

            Assert.AreEqual(EPreviewResolveStatus.Unavailable, status, "数据未就绪就是 Unavailable，不是表内无此 ID");
            Assert.IsNull(text);
            Assert.IsNull(language, "未就绪时点不出是哪一门语言");
        }

        [Test]
        public void EnginePreview_Loaded_ResolvesText_AndSeparatesBlankFromMissing()
        {
            LoadStrings("ui.title", "Title", "标题");
            _handler.Strings["ui.blank"] = new List<string> { "   ", "空" };
            Assert.AreEqual("Title", _handler.GetTextFromId("ui.title"), "先完成首载");

            string text = null;
            Language language = null;
            Assert.AreEqual(EPreviewResolveStatus.Resolved, LocalizationService.ResolveFromEngine(_handler.Engine, "ui.title", ref text, ref language));
            Assert.AreEqual("Title", text);
            Assert.AreEqual(English, language);

            Assert.AreEqual(EPreviewResolveStatus.BlankCell, LocalizationService.ResolveFromEngine(_handler.Engine, "ui.blank", ref text, ref language), "有这条但当前语言留空");
            Assert.AreEqual(EPreviewResolveStatus.MissingId, LocalizationService.ResolveFromEngine(_handler.Engine, "ui.absent", ref text, ref language), "表内没有这条");
            Assert.AreEqual(EPreviewResolveStatus.Unavailable, LocalizationService.ResolveFromEngine(null, "ui.title", ref text, ref language), "没有引擎就是未就绪");
        }

        #endregion

        #region 配置表数据源 [CONFIG TABLE SOURCE]

        [Test]
        public void ConfigTableBackendWithoutLocalizationCapability_StaysNotReadyAndRetryable()
        {
            // 配置表后端不提供多语言能力（兜底后端）：没有可读的语言自报 → 保持未就绪可重试，不回落任何全局注册表
            var original = ConfigTableService.Internal_PeekHandler();
            ConfigTableService.Internal_UseHandler(new DefaultConfigTableBackend());
            var handler = new ConfigTableLocalizationBackend();
            // 关掉重试节流：节流内的重试会让日志条数随机器快慢漂移
            handler.Engine.RetryIntervalSeconds = 60f;
            ((IServiceLifecycle)handler).Initialize();

            try
            {
                // 兜底后端自己不再报错；只有引擎拒载那一条 Error
                UtfLogExpect.Error();

                Assert.AreEqual("ui.title", handler.GetTextFromId("ui.title"));
                Assert.AreEqual("ui.title", handler.GetTextFromId("ui.title"), "未就绪后必须保持可重试而非哑死");
                Assert.AreEqual(0, handler.EntryCount);
                Assert.AreEqual(0, handler.LoadedLanguages.Count);
                AssertLogCaptured(ELogLevel.Error, "generate config first");
            }
            finally
            {
                ((IServiceLifecycle)handler).Destroy();
                ConfigTableService.Internal_UseHandler(original);
            }
        }

        [Test]
        public void ConfigTableBackendWithLocalizationCapability_SuppliesHeaderAndColumns()
        {
            // 配置表后端提供多语言能力：语言头与词条列都经它取，不存在「整批行表再切列」的第二条路径
            var original = ConfigTableService.Internal_PeekHandler();
            var stub = ConfigTable.ConfigTableCapabilityStub.CreateBilingual();
            ConfigTableService.Internal_UseHandler(stub);
            var handler = new ConfigTableLocalizationBackend();
            handler.Engine.ApplyPreference("en", "SavedSetting");
            ((IServiceLifecycle)handler).Initialize();

            try
            {
                Assert.AreEqual("Title", handler.GetTextFromId("ui.title"), "首启语言（英语）的列经多语言能力取到");
                Assert.AreEqual(2, handler.LoadedLanguages.Count, "语言头即配置表的自报");
                Assert.AreEqual(1, stub.CodeReadCount, "语言自报只读一次");

                handler.ChangeLanguage("zh-Hans");
                Assert.AreEqual("标题", handler.GetTextFromId("ui.title"), "切换只装目标列");
            }
            finally
            {
                ((IServiceLifecycle)handler).Destroy();
                ConfigTableService.Internal_UseHandler(original);
            }
        }

        [Test]
        public void ResolveLanguages_UnknownCodesBecomeCustomLanguagesInOrder()
        {
            // 项目自定义语言（不在内置表）随表发行：按自定义语言直通且列序不被重排
            var languages = LocalizationService.ResolveLanguages(new[] { "zh-Hans", "Klingon" });

            Assert.AreEqual(2, languages.Count);
            Assert.AreSame(Language.ChineseSimplified, languages[0]);
            Assert.IsTrue(languages[1].Custom);
            Assert.AreEqual("Klingon", languages[1].Code);
        }

        #endregion

        #region 加载失败闸门 [LOAD FAILURE GATES]

        [Test]
        public void LoadThrowing_LogsOnlyOnceAcrossQueries()
        {
            // 数据源抛异常必须与空批同待遇：表未就绪期间每个 localizer/查询都在重试，无闸门即异常堆栈风暴
            _handler.ThrowOnLoad = new InvalidOperationException("probe tables not ready");
            UtfLogExpect.Error();

            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));
            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));
            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));
            Assert.GreaterOrEqual(_handler.LoadCallCount, 1, "未就绪时应保持重试语义");
            AssertLogCaptured(ELogLevel.Error, "probe tables not ready");
        }

        [Test]
        public void NoLanguage_LogsOnlyOnceAcrossSwitchAttempts()
        {
            UtfLogExpect.Error();
            UtfLogExpect.Error();

            _handler.ChangeLanguage(English);
            _handler.ChangeLanguage(Chinese);
            AssertLogCaptured(ELogLevel.Error, "generate config first");
            AssertLogCaptured(ELogLevel.Error, "No language available");
        }

        #endregion

        #region 数据重载 [RELOAD]

        [Test]
        public void ReloadTexts_SwapsBatch()
        {
            LoadStrings("ui.title", "Title", "标题");
            _handler.ChangeLanguage(English);
            Assert.AreEqual("Title", _handler.GetTextFromId("ui.title"));

            _handler.Strings["ui.title"] = new List<string> { "TitleV2", "标题V2" };
            _handler.ReloadTexts();

            Assert.AreEqual("TitleV2", _handler.GetTextFromId("ui.title"));
            Assert.AreEqual(2, _handler.LoadCallCount);
        }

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

        [Test]
        public void ReloadTexts_WhenTheTargetColumnIsMissing_KeepsPreviousSnapshot()
        {
            LoadStrings("ui.title", "Title", "标题");
            _handler.ChangeLanguage(English);

            _handler.BrokenColumns.Add(English.Code);
            UtfLogExpect.Error();
            _handler.ReloadTexts();

            Assert.AreEqual("Title", _handler.GetTextFromId("ui.title"), "新语言头下取不到当前语言的列：上一份快照原样保留");
            Assert.AreEqual(English, _handler.CurrentLanguage);
        }

        [Test]
        public void ReloadTexts_WhenCurrentLanguageIsDropped_FallsBackToTheDetectedLanguage()
        {
            LoadStrings("ui.title", "Title", "标题");
            _handler.ChangeLanguage(Chinese);
            Assert.AreEqual(Chinese, _handler.CurrentLanguage);

            // 热更后新语言头砍掉了中文：回到检测链给的语言（英语），而不是停在已不存在的语言上
            _handler.Languages = new List<Language> { English };
            _handler.Strings = new Dictionary<string, List<string>> { ["ui.title"] = new List<string> { "TitleV2" } };
            _handler.ReloadTexts();

            Assert.AreEqual(English, _handler.CurrentLanguage);
            Assert.AreEqual(0, _handler.CurrentLanguageIndex);
            Assert.AreEqual("TitleV2", _handler.GetTextFromId("ui.title"));
        }

        [Test]
        public void ReloadTexts_SameLanguage_ReinjectsAndRaisesEvent()
        {
            // 语言未变时 ChangeLanguage 早退，但词条内容可能已更新——重载必须强制重注入并广播
            LoadStrings("ui.title", "Title", "标题");
            _handler.ChangeLanguage(English);
            var container = new GameObject(nameof(ReloadTexts_SameLanguage_ReinjectsAndRaisesEvent));
            var localizer = container.AddComponent<L10nProbeLocalizer>();

            try
            {
                _handler.AddLocalizer(localizer);
                var eventCount = 0;
                _handler.onLanguageChanged += _ => eventCount++;
                var localizeBefore = localizer.LocalizeCount;

                _handler.ReloadTexts();

                Assert.Greater(localizer.LocalizeCount, localizeBefore, "语言未变也必须强制重注入");
                Assert.AreEqual(1, eventCount, "语言未变也必须广播一次，订阅方才拿得到新文案");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(container);
            }
        }

        [Test]
        public void ReloadTexts_DuringReinjection_IsIgnored()
        {
            // 重注入回调里触发重载会让快照与事件顺序失效：拦下并说明，而不是在半切换状态里换批
            LoadStrings("ui.title", "Title", "标题");
            var target = OtherLoadedLanguage();
            var container = new GameObject(nameof(ReloadTexts_DuringReinjection_IsIgnored));
            var localizer = container.AddComponent<L10nProbeLocalizer>();

            try
            {
                _handler.AddLocalizer(localizer);
                localizer.OnLocalized = () => _handler.ReloadTexts();
                UtfLogExpect.Error();

                _handler.ChangeLanguage(target);

                AssertLogCaptured(ELogLevel.Error, "a language switch is already in progress");
                Assert.AreEqual(target, _handler.CurrentLanguage, "被拦下的重载不得打断本次切换");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(container);
            }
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

        [Test]
        public void RemoveLocalizer_BeforeReplay_CancelsPendingRegistration()
        {
            var original = LocalizationService.Internal_UseHandler(null);
            var container = new GameObject(nameof(RemoveLocalizer_BeforeReplay_CancelsPendingRegistration));
            var localizer = container.AddComponent<L10nProbeLocalizer>();

            try
            {
                LocalizationService.AddLocalizer(localizer);
                LocalizationService.RemoveLocalizer(localizer); // 尚在挂起即取消

                LocalizationService.Internal_UseHandler(_handler);
                LocalizationService.Internal_ReplayPendingLocalizers();

                Assert.AreEqual(0, CountRegistrationOf(localizer), "已取消的挂起注册不得回放进后端");
            }
            finally
            {
                LocalizationService.Internal_UseHandler(original);
                UnityEngine.Object.DestroyImmediate(container);
            }
        }

        [Test]
        public void AddLocalizer_SameInstanceTwice_RegistersOnce()
        {
            var container = new GameObject(nameof(AddLocalizer_SameInstanceTwice_RegistersOnce));
            var localizer = container.AddComponent<L10nProbeLocalizer>();

            try
            {
                _handler.AddLocalizer(localizer);
                _handler.AddLocalizer(localizer);
                _handler.AddLocalizer(null); // 空引用直接忽略

                Assert.AreEqual(1, CountRegistrationOf(localizer));
                Assert.AreEqual(1, _handler.Engine.LocalizerCount);
            }
            finally
            {
                _handler.RemoveLocalizer(localizer);
                UnityEngine.Object.DestroyImmediate(container);
            }
        }

        #endregion

        #region 语言解析 [LANGUAGE RESOLUTION]

        [Test]
        public void BuiltInLanguages_AreSharedInstances()
        {
            Assert.AreSame(Language.English, Language.English);
            Assert.AreSame(Language.BuiltinLanguages, Language.BuiltinLanguages);
            Assert.AreSame(Language.BuiltinLanguages[0], Language.Unspecified);
        }

        [Test]
        public void SystemLanguage_ConvertsBothWays()
        {
            Language detected = SystemLanguage.ChineseSimplified;
            Assert.AreSame(Chinese, detected);
            Assert.AreEqual(SystemLanguage.ChineseSimplified, (SystemLanguage)Chinese);
            // 自定义语言不参与 SystemLanguage 转换
            Assert.AreEqual(SystemLanguage.Unknown, (SystemLanguage)new Language("Klingon", "tlh"));
            // Unknown 不在内置语言表里，转换结果落到 Unspecified
            Assert.AreEqual(Language.Unspecified, (Language)SystemLanguage.Unknown);
        }

        [Test]
        public void ToLanguage_IgnoresCaseAndFallsBackToDefault()
        {
            Assert.AreEqual(English, LocalizationService.ToLanguage("EN", false));
            Assert.AreEqual(Chinese, LocalizationService.ToLanguage("chineseSimplified", false));
            Assert.AreEqual(Chinese, LocalizationService.ToLanguage("zh-hans", false));
            Assert.AreEqual(LocalizationService.DefaultLanguage, LocalizationService.ToLanguage("klingon", false));
        }

        [Test]
        public void TryGetBuiltInLanguage_DoesNotSilentlyDefault()
        {
            Assert.IsTrue(LocalizationService.TryGetBuiltInLanguage("zh-Hans", out var chinese));
            Assert.AreEqual(Chinese, chinese);
            Assert.IsTrue(LocalizationService.TryGetBuiltInLanguage("JAPANESE", out var japanese));
            Assert.AreEqual(Japanese, japanese);
            // ToLanguage 会把认不出的输入落到默认语言，配置校验要能区分"写错了"和"就是要默认语言"
            Assert.IsFalse(LocalizationService.TryGetBuiltInLanguage("zh-CN", out _));
            Assert.IsFalse(LocalizationService.TryGetBuiltInLanguage(null, out _));
        }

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

        internal override void Localize()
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
