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
            _savedConfigTableHandler = ConfigTableService.Internal_PeekBackend();
            // 本组主语优先读外观上注册的那份后端；别的夹具会往里塞探针，不快照就会看错对象
            _savedFacadeHandler = LocalizationService.Internal_PeekBackend();
            _savedEditorLanguage = LocalizationServiceSettings.EditorLanguage;
        }

        [TearDown]
        public void TearDown()
        {
            ConfigTableService.Internal_UseBackend(_savedConfigTableHandler);
            LocalizationService.Internal_UseBackend(_savedFacadeHandler);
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
        public void HandlerWithoutSelfReport_YieldsNoLanguages()
        {
            // 数据源不覆写语言自报就没有语言可报，框架不替它编一份
            var handler = new L10nProbeHandler();
            Assert.AreEqual(0, handler.Engine.ExportedLanguageCodes.Length, "不自报的数据源给出空序列");
            Assert.AreEqual(0, handler.Engine.ExportedLanguages.Count);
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

        [Test]
        public void LanguageCandidateCodes_KeepOnlyTheSentinelWhileNothingIsReported()
        {
            // 兜底后端不提供多语言能力：自报为空，且它自己不再逐调用报错
            ConfigTableService.Internal_UseBackend(new DefaultConfigTableBackend());

            Assert.AreEqual(0, LocalizationService.ExportedLanguages.Count, "兜底后端不自报语言");

            var candidates = LocalizationServiceSettings.GetLanguageCandidateCodes();
            Assert.AreEqual(1, candidates.Count, "数据源没自报语言时只剩未选哨兵");
            Assert.AreEqual(Language.Unspecified.Code, candidates[0]);

            ConfigTableService.Internal_UseBackend(_savedConfigTableHandler);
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

    }
}
