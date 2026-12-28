using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.ConfigTable;
using Moirai.Atropos.Localization;
using NUnit.Framework;

namespace Service.Localization
{
    /// <summary>
    /// 导出语言自报的门禁：语言选择面由数据源决定，编辑器候选只取数据源自报。
    /// </summary>
    /// <remarks>
    /// 「未自报即只剩哨兵」那一格用包内兜底后端 <c>DefaultConfigTableBackend</c> 造：本装配不建
    /// <see cref="IConfigTableService"/> 实现类，那类经 [SerializeReference] 进生产资产的 Inspector 下拉。
    /// </remarks>
    [TestFixture]
    public sealed class LocalizationExportedLanguageTests
    {
        private IConfigTableService _savedConfigTableHandler;
        private ILocalizationService _savedFacadeHandler;
        private string _savedEditorLanguage;

        [SetUp]
        public void SetUp()
        {
            _savedConfigTableHandler = ConfigTableService.Internal_PeekHandler();
            // 本组主语优先读外观上注册的那份后端；别的夹具会往里塞探针，不快照就会看错对象
            _savedFacadeHandler = LocalizationService.Internal_PeekHandler();
            _savedEditorLanguage = LocalizationServiceSettings.EditorLanguage;
        }

        [TearDown]
        public void TearDown()
        {
            ConfigTableService.Internal_UseHandler(_savedConfigTableHandler);
            LocalizationService.Internal_UseHandler(_savedFacadeHandler);
            LocalizationServiceSettings.EditorLanguage = _savedEditorLanguage;
            LocalizationService.InvalidateEditorPreview();
        }

        [Test]
        public void ExportedLanguages_FollowTheSelfReportedOrder()
        {
            var reported = ConfigTableService.GetLocalizationLanguageCodesForEditor();
            if (reported.Count == 0)
            {
                Assert.Ignore("宿主数据源没有自报语言（未转表），列序对齐无从验证。");
                return;
            }

            var exported = LocalizationService.ExportedLanguages;
            Assert.AreEqual(reported.Count, exported.Count, "导出语言数等于数据源自报数");
            for (var i = 0; i < reported.Count; i++)
            {
                Assert.AreEqual(reported[i], exported[i].Code, "列序即自报序，第 " + i + " 格不得错位");
            }
        }

        [Test]
        public void ExportedLanguages_SkipTheSentinelAndPairWithTheirCodes()
        {
            var languages = LocalizationService.ExportedLanguages;
            if (languages.Count == 0)
            {
                Assert.Ignore("宿主数据源没有自报语言（未转表），成对关系无从验证。");
                return;
            }

            // 候选值即语言 Code：先钉长度再逐格比（自报里有空码或重码时 resolved 会比 raw 短，只比下标会指错格子）
            var codes = LocalizationServiceSettings.GetLanguageCandidateCodes();
            Assert.AreEqual(languages.Count + 1, codes.Count, "本宿主的自报没有空码与重码，两列应等长");
            for (var i = 0; i < languages.Count; i++)
            {
                Assert.AreEqual(codes[i + 1], languages[i].Code, "逐格对齐");
                Assert.AreNotEqual(Language.Unspecified, languages[i], "Unspecified 是未选哨兵，不该由数据源当语言报出来");
            }
        }

        [Test]
        public void HandlerWithoutSelfReport_YieldsNoLanguages()
        {
            // 数据源不覆写语言自报就没有语言可报，框架不替它编一份
            var handler = new L10nProbeHandler();
            Assert.AreEqual(0, handler.Engine.ExportedLanguageCodes.Length, "不自报的数据源给出空序列");
            Assert.AreEqual(0, handler.Engine.ExportedLanguages.Count);
        }

        [Test]
        public void ExportedLanguages_AreResolvedOncePerDataSourceInstance()
        {
            var handler = new L10nProbeHandler { Languages = { Language.ChineseSimplified, Language.English } };

            var first = handler.Engine.ExportedLanguages;
            var second = handler.Engine.ExportedLanguages;

            Assert.AreSame(second, first, "自报序列没换就不重解析：候选每次重绘都读，语言数组不该重复分配");
            Assert.AreEqual(1, handler.LoadCallCount, "自报只问数据源一次");
            Assert.AreEqual(0, handler.ColumnLoadCount, "读自报不得装载任何列");
        }

        [Test]
        public void InvalidatingExportedLanguages_RereadsTheDataSource()
        {
            // 转表回写后数据源的语言集合可能已变：显式作废后下一次读数重新问数据源
            var handler = new L10nProbeHandler { Languages = { Language.English } };
            Assert.AreEqual(1, handler.Engine.ExportedLanguages.Count);

            handler.Languages.Add(Language.ChineseSimplified);
            Assert.AreEqual(1, handler.Engine.ExportedLanguages.Count, "没作废之前仍是旧读数");

            handler.Engine.InvalidateExportedLanguages();
            Assert.AreEqual(2, handler.Engine.ExportedLanguages.Count);
            Assert.AreEqual(2, handler.LoadCallCount);
        }

        /// <summary>
        /// 自报面与装载面分档：数据源自报了语言，不代表运行期已经可用。
        /// </summary>
        /// <remarks>把它们并成一条读取会让「未就绪保持重试」的语义静默失效。</remarks>
        [Test]
        public void SelfReportStaysAvailableWhileTheLoadPathIsStillNotReady()
        {
            var reported = ConfigTableService.GetLocalizationLanguageCodesForEditor();
            if (reported.Count == 0)
            {
                Assert.Ignore("宿主数据源没有自报语言（未转表），两档分界无从验证。");
                return;
            }

            // 默认数据源在非播放态的自报读 Settings 里配置的那份；它不在容器里，运行期装载面恒为未就绪
            var probe = new ConfigTableLocalizationBackend();
            Assert.IsFalse(probe.IsDataLoaded, "装载面：不在容器里就没有可取的列，按未就绪处理");
            Assert.AreEqual(reported.Count, probe.Engine.ExportedLanguageCodes.Length, "自报面在非播放态仍读得到");
        }

        [Test]
        public void ExportedLanguages_ReuseOneCacheWhileTheSourceIsUnchanged()
        {
            var first = LocalizationService.ExportedLanguages;
            var second = LocalizationService.ExportedLanguages;
            Assert.AreSame(second, first, "自报序列没换就不重解析：候选每次重绘都读，语言与代码数组不该重复分配");

            foreach (var language in first)
            {
                if (!LocalizationService.TryGetBuiltInLanguage(language.Code, out var builtIn)) continue;
                Assert.AreSame(builtIn, language, "命中内置语言要复用全局语言表那一份，不新建对象");
            }
        }

        [Test]
        public void LanguageCandidateCodes_ListTheSentinelThenEveryExportedCode()
        {
            var candidates = LocalizationServiceSettings.GetLanguageCandidateCodes();
            var exported = LocalizationService.ExportedLanguages;

            Assert.AreEqual(Language.Unspecified.Code, candidates[0], "首格恒为未选哨兵");
            Assert.AreEqual(exported.Count + 1, candidates.Count, "候选 = 哨兵 + 导出语言，不铺内置语言全集");
            for (var i = 0; i < exported.Count; i++)
            {
                Assert.AreEqual(exported[i].Code, candidates[i + 1], "候选值即落盘值：语言 Code");
            }
        }

        [Test]
        public void LanguageCandidateCodes_KeepOnlyTheSentinelWhileNothingIsReported()
        {
            // 兜底后端不提供多语言能力：自报为空，且它自己不再逐调用报错
            ConfigTableService.Internal_UseHandler(new DefaultConfigTableBackend());

            Assert.AreEqual(0, LocalizationService.ExportedLanguages.Count, "兜底后端不自报语言");

            var candidates = LocalizationServiceSettings.GetLanguageCandidateCodes();
            Assert.AreEqual(1, candidates.Count, "数据源没自报语言时只剩未选哨兵");
            Assert.AreEqual(Language.Unspecified.Code, candidates[0]);

            ConfigTableService.Internal_UseHandler(_savedConfigTableHandler);
            // 自报缓存只在解析那趟问后端：换回数据源后要显式作废，这也正是「转表回写」走的同一条口子
            LocalizationService.InvalidateEditorPreview();
            if (ConfigTableService.GetLocalizationLanguageCodesForEditor().Count == 0)
            {
                Assert.Ignore("宿主数据源没有自报语言（未转表），还原后的刷新无从验证。");
                return;
            }

            Assert.Greater(LocalizationServiceSettings.GetLanguageCandidateCodes().Count, 1,
                "还原处理器后候选要跟着回来：缓存按自报序列换旧，不能钉死在空自报上");
        }

        [Test]
        public void FormatLanguageOptionLabel_ShowsTheCodeThatGetsStored()
        {
            foreach (var code in LocalizationServiceSettings.GetLanguageCandidateCodes())
            {
                StringAssert.Contains(code, LocalizationServiceSettings.FormatLanguageOptionLabel(code),
                    "标签点明选中后落盘的那串 Code");
            }

            // 认不出的代码原样显示 Code，不伪装成某门内置语言
            Assert.AreEqual("xx-YY", LocalizationServiceSettings.FormatLanguageOptionLabel("xx-YY"));
        }

        [Test]
        public void IsEditorLanguageUnspecified_TreatsBothSentinelSpellingsAsUnchosen()
        {
            Assert.IsTrue(LocalizationService.IsEditorLanguageUnspecified(Language.Unspecified.Code));
            Assert.IsTrue(LocalizationService.IsEditorLanguageUnspecified(Language.Unspecified.Name));
            Assert.IsTrue(LocalizationService.IsEditorLanguageUnspecified("unspecified"), "哨兵判定不认大小写");

            Assert.IsFalse(LocalizationService.IsEditorLanguageUnspecified(Language.ChineseSimplified.Code));
            Assert.IsFalse(LocalizationService.IsEditorLanguageUnspecified(null), "空值交给检测链往下解析");
            Assert.IsFalse(LocalizationService.IsEditorLanguageUnspecified(string.Empty));
        }

        /// <summary>
        /// 候选里出现得了的自定义语言，预览也得认：否则 Inspector 里看到的是默认语言的译文，与运行期实际显示的不一致。
        /// </summary>
        [Test]
        public void CustomEditorLanguage_PreviewsItsOwnColumn()
        {
            // 表里发行的自定义语言不在内置语言表里，编辑器语言只能按 Code 在语言头里认回来
            var klingon = new Language("tlh", "tlh");
            var handler = new L10nProbeHandler().PinnedTo(Language.English);
            handler.Languages = new List<Language> { Language.English, klingon };
            handler.Strings = new Dictionary<string, List<string>>
            {
                ["ui.title"] = new List<string> { "Title", "Qapla'" },
            };
            LocalizationService.Internal_UseHandler(handler);
            LocalizationServiceSettings.EditorLanguage = "tlh";
            LocalizationService.InvalidateEditorPreview();

            var status = LocalizationService.ResolvePreviewText("ui.title", out var text, out var language);

            Assert.AreEqual(EPreviewResolveStatus.Resolved, status);
            Assert.AreEqual("Qapla'", text, "编辑器语言是表里的自定义语言时，预览必须取那一列");
            Assert.AreEqual("tlh", language?.Code, "预览点名的语言就是选中的那门");
        }
    }
}
