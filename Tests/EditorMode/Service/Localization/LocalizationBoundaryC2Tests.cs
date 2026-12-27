using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Localization;
using NUnit.Framework;

namespace Service.Localization
{
    /// <summary>
    /// 语言偏好检测链的门禁：引擎在每次语言操作前自己走检测链，读数只有原值与来路两样。
    /// </summary>
    /// <remarks>
    /// 旧设计的交接点漏一处不会编译报错，只表现为「首启语言落到语言表首项且没人报错」；现在没有交接点，
    /// 本组改钉「引擎确实在用之前走了一遍检测链」：批的首列故意放一门与检测链结果不同的语言。
    /// 存档里的语言键与编辑器设置都是跨会话的真实状态，夹具自己清出来再还回去。
    /// </remarks>
    [TestFixture]
    public sealed class LocalizationBoundaryC2Tests
    {
        private string _savedEditorLanguage;
        private string _savedLanguageCode;
        private bool _hadSavedLanguage;
        private ILocalizationService _savedFacadeHandler;

        [SetUp]
        public void SetUp()
        {
            _savedEditorLanguage = LocalizationServiceSettings.EditorLanguage;
            _savedFacadeHandler = LocalizationService.Internal_PeekHandler();
            _hadSavedLanguage = LocalizationSettingsPolicy.TryLoad(out _savedLanguageCode);
            LocalizationSettingsPolicy.Remove();
        }

        [TearDown]
        public void TearDown()
        {
            LocalizationServiceSettings.EditorLanguage = _savedEditorLanguage;
            LocalizationService.Internal_UseHandler(_savedFacadeHandler);
            LocalizationSettingsPolicy.Remove();
            if (_hadSavedLanguage) LocalizationSettingsPolicy.Save(_savedLanguageCode);
        }

        /// <summary>
        /// 建一份「首列与检测链结果不同」的两语言批：日语在首列，英语在次列。
        /// </summary>
        private static L10nProbeHandler CreateJaEnProbe()
        {
            return new L10nProbeHandler
            {
                Languages = new List<Language> { Language.Japanese, Language.English },
                Strings = new Dictionary<string, List<string>>
                {
                    ["ui.title"] = new List<string> { "タイトル", "Title" }
                },
            };
        }

        [Test]
        public void PinnedPreference_ResolvesAgainstTheHandlerOwnBatch()
        {
            var handler = CreateJaEnProbe();
            handler.Engine.ApplyPreference(Language.ChineseSimplified.Code, "EditorSetting");
            ((IServiceLifecycle)handler).Initialize();
            try
            {
                _ = handler.GetTextFromId("ui.title");   // 装载并落实首启语言

                Assert.AreEqual(2, handler.LanguageCount, "语言头已就绪：首列日语、次列英语");
                // 本批没有 zh-Hans：按默认语言英语兜底，而不是退到表首项日语
                Assert.AreEqual(Language.English, handler.CurrentLanguage,
                    "可用性按本实例的语言头判，头里没有时落默认语言");
                Assert.AreEqual(1, handler.CurrentLanguageIndex);
            }
            finally
            {
                ((IServiceLifecycle)handler).Destroy();
            }
        }

        [Test]
        public void ServiceEntry_RunsTheDetectionChainBeforeTheHandlerUsesIt()
        {
            LocalizationServiceSettings.EditorLanguage = Language.English.Code;

            var probe = CreateJaEnProbe();
            ((IServiceLifecycle)probe).Initialize();
            LocalizationService.Internal_UseHandler(probe);
            try
            {
                LocalizationService.ReloadTexts();

                // 表首项是日语：没走检测链就解析会兜到日语，这一格因此分得出「走过了」与「没走过」
                Assert.AreEqual(Language.English, probe.CurrentLanguage,
                    "服务入口要在引擎用之前走一遍检测链，解析到编辑器设置的那门语言");
            }
            finally
            {
                LocalizationService.Internal_UseHandler(_savedFacadeHandler);
                ((IServiceLifecycle)probe).Destroy();
            }
        }

        [Test]
        public void DirectHandlerEntry_RunsTheDetectionChainToo()
        {
            LocalizationServiceSettings.EditorLanguage = Language.English.Code;

            var probe = CreateJaEnProbe();
            ((IServiceLifecycle)probe).Initialize();
            try
            {
                // 越过外观直接问处理器：检测链照样在用之前走一遍，不依赖调用方
                Assert.AreEqual(Language.English, probe.CurrentLanguage, "读当前语言即解析检测链读数");
                Assert.AreEqual("EditorSetting", probe.Engine.PreferredSource);
            }
            finally
            {
                ((IServiceLifecycle)probe).Destroy();
            }
        }

        [Test]
        public void DetectionChain_ReportsTheEditorSettingAndItsSource()
        {
            LocalizationServiceSettings.EditorLanguage = Language.Japanese.Code;

            var (raw, source) = LanguagePreference.Detect();

            Assert.AreEqual(Language.Japanese.Code, raw, "编辑器设置优先于存档与系统语言");
            Assert.AreEqual("EditorSetting", source);
            Assert.AreEqual("EditorSetting", LocalizationService.LastLanguageSource,
                "来源标签在读检测链那一刻就成立，诊断不问谁在用");
        }

        [Test]
        public void DetectionChain_TreatsTheSentinelAsUnchosen()
        {
            LocalizationServiceSettings.EditorLanguage = Language.Unspecified.Code;

            // 只断「不是编辑器设置这一路」：往下走的是系统语言还是别的由机器决定，钉死就成了假红
            var (raw, source) = LanguagePreference.Detect();

            Assert.AreNotEqual("EditorSetting", source, "Unspecified 是未选哨兵，不能当作用户选了一门语言");
            Assert.IsFalse(string.IsNullOrEmpty(raw));
        }

        [Test]
        public void DetectionChain_IgnoresAnEmptyEditorSettingWithoutShortCircuiting()
        {
            LocalizationServiceSettings.EditorLanguage = string.Empty;

            // 空值必须继续往下走存档/系统语言，而不是当"用户选了空串"提前返回
            Assert.AreNotEqual("EditorSetting", LanguagePreference.Detect().Source,
                "空字符串不是语言选择：它曾把整条检测链跳掉，最终静默落成默认语言");
        }

        [Test]
        public void DetectionChain_SavedSettingWinsOverSystemLanguage()
        {
            LocalizationServiceSettings.EditorLanguage = Language.Unspecified.Code;
            LocalizationSettingsPolicy.Save(Language.Japanese.Code);

            var (raw, source) = LanguagePreference.Detect();

            Assert.AreEqual("SavedSetting", source, "用户显式切换过的语言优先于系统语言");
            Assert.AreEqual(Language.Japanese.Code, raw);
        }

        [Test]
        public void PublicTwinStillReportsTheSettingSource()
        {
            LocalizationServiceSettings.EditorLanguage = Language.Japanese.Code;

            string source = null;
            var language = LocalizationService.GetCurrentLanguage(false, ref source);

            Assert.AreEqual("EditorSetting", source, "公共孪生的读数与回传不变");
            Assert.AreEqual(Language.Japanese, language, "身份解析档不碰语言头，结果与批态无关");
        }

        [Test]
        public void ReadingCurrentLanguageDoesNotCommitState()
        {
            var handler = CreateJaEnProbe();
            handler.Engine.ApplyPreference(Language.Japanese.Code, "EditorSetting");
            try
            {
                // 读一遍：解析出日语，但只解析不提交——装载或显式切换那一趟才写当前语言
                Assert.AreEqual(Language.Japanese, handler.CurrentLanguage, "先确认解析给了日语");
                Assert.IsFalse(handler.IsDataLoaded, "读 CurrentLanguage 不得触发装载");
                Assert.AreEqual(0, handler.LoadCallCount, "读 CurrentLanguage 不得打数据源");
                Assert.IsNull(handler.Engine.LastAcceptedLanguage, "读 CurrentLanguage 不是一次受理的切换");
            }
            finally
            {
                ((IServiceLifecycle)handler).Destroy();
            }
        }

        [Test]
        public void EditorLanguageChange_RefreshesTheEngineReadings()
        {
            var handler = CreateJaEnProbe();
            LocalizationService.Internal_UseHandler(handler);
            try
            {
                LocalizationServiceSettings.EditorLanguage = Language.Japanese.Code;
                LocalizationService.ApplyEditorLanguagePreference();

                Assert.AreEqual("EditorSetting", LocalizationService.LastLanguageSource, "来源标签由检测链给出");
                Assert.AreEqual("EditorSetting", handler.Engine.PreferredSource,
                    "编辑器改语言后，引擎的下一次语言操作用上新读数");
                Assert.AreEqual(Language.Japanese, handler.CurrentLanguage);
            }
            finally
            {
                LocalizationService.Internal_UseHandler(_savedFacadeHandler);
            }
        }
    }
}
