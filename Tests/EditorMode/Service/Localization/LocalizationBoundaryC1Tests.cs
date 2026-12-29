using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Localization;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;

namespace Service.Localization
{
    /// <summary>
    /// 可用性判定的归一门禁：公共 ToLanguage(str, onlySupported: true) 与处理器引擎自己的判定必须同源同结果。
    /// </summary>
    /// <remarks>
    /// 判定曾经有两份实现：外观那份问「已注册的处理器」，处理器那份按自己判。独立实例因此会被别人的批态改写答案。
    /// 本组钉的是「实现只剩一份」：外观在判定档委派引擎的 <c>ResolvePreference</c>。
    /// </remarks>
    [TestFixture]
    public sealed class LocalizationBoundaryC1Tests
    {
        private ILocalizationService _savedFacadeHandler;
        private string _savedLanguageCode;
        private bool _hadSavedLanguage;

        [SetUp]
        public void SetUp()
        {
            _savedFacadeHandler = LocalizationService.Internal_PeekHandler();
            // 语言键是跨会话的真实存档：用例自己把它清出来，收尾再原样还回去，别把答案漏给后面的夹具
            _hadSavedLanguage = LocalizationSettingsPolicy.TryLoad(out _savedLanguageCode);
            LocalizationSettingsPolicy.Remove();
        }

        [TearDown]
        public void TearDown()
        {
            LocalizationService.Internal_UseHandler(_savedFacadeHandler);
            LocalizationSettingsPolicy.Remove();
            if (_hadSavedLanguage) LocalizationSettingsPolicy.Save(_savedLanguageCode);
        }

        private static L10nProbeHandler CreateTwoLanguageProbe()
        {
            var probe = new L10nProbeHandler { Languages = { Language.Japanese, Language.English } };
            probe.Strings["ui.title"] = new List<string> { "タイトル", "Title" };
            // 探针的偏好钉在批内的英语，首启结果因此与机器无关
            probe.PinnedTo(Language.English);
            ((IServiceLifecycle)probe).Initialize();
            // 列得真的装上：引擎在语言头未就绪时把可用性判定退化成身份解析，那时这一组断言测不到判定档
            _ = probe.GetTextFromId("ui.title");
            return probe;
        }

        [Test]
        public void PublicToLanguage_DelegatesToTheRegisteredHandlerResolution()
        {
            var probe = CreateTwoLanguageProbe();
            try
            {
                LocalizationService.Internal_UseHandler(probe);

                // zh-Hans 是内置语言但不在本批 ⇒ 两扇门必须给同一个答案
                Assert.AreEqual(GameApp.Localization.DefaultLanguage, GameApp.Localization.ToLanguage("zh-Hans", true));
                Assert.AreEqual(GameApp.Localization.DefaultLanguage, probe.Engine.ResolvePreference("zh-Hans"));
                Assert.AreEqual(Language.Japanese, probe.Engine.ResolvePreference("ja"), "批内的语言按批内结果给");
            }
            finally
            {
                ((IServiceLifecycle)probe).Destroy();
            }
        }

        [Test]
        public void ExplicitSwitch_ThroughService_PersistsTheLanguage()
        {
            var probe = CreateTwoLanguageProbe();
            try
            {
                LocalizationService.Internal_UseHandler(probe);

                GameApp.Localization.ChangeLanguage(Language.Japanese);

                Assert.AreEqual(Language.Japanese, probe.CurrentLanguage, "先确认切换真的发生了");
                Assert.IsTrue(LocalizationSettingsPolicy.TryLoad(out var code), "显式切换要落存档");
                Assert.AreEqual("ja", code, "落盘的是语言 Code");
            }
            finally
            {
                ((IServiceLifecycle)probe).Destroy();
            }
        }

        [Test]
        public void ExplicitSwitch_ThroughHandlerDirectly_DoesNotPersist()
        {
            var probe = CreateTwoLanguageProbe();
            try
            {
                LocalizationService.Internal_UseHandler(probe);

                // 越过服务外观直接调处理器：切换照常发生，但持久化是服务的政策，后端自己不再写
                probe.ChangeLanguage(Language.English);

                Assert.AreEqual(Language.English, probe.CurrentLanguage, "先确认切换真的发生了，否则这条判据恒真");
                Assert.IsFalse(LocalizationSettingsPolicy.TryLoad(out _), "写入时机已上移服务，后端不得再落存档");
            }
            finally
            {
                ((IServiceLifecycle)probe).Destroy();
            }
        }

        [Test]
        public void FirstLaunchResolution_DoesNotPersist()
        {
            var probe = CreateTwoLanguageProbe();
            try
            {
                LocalizationService.Internal_UseHandler(probe);

                // 装载期自己解析出来的语言（检测链给的，不是用户点的）不得固化进存档
                Assert.AreNotEqual(Language.Unspecified, probe.CurrentLanguage, "先确认首启解析真的给了门语言，否则这条判据恒真");
                Assert.IsFalse(LocalizationSettingsPolicy.TryLoad(out _), "首启自动解析不得写存档");
            }
            finally
            {
                ((IServiceLifecycle)probe).Destroy();
            }
        }

    }
}
