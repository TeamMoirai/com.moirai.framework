using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Debugger;
using Moirai.Atropos.Localization;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;

namespace Service.Localization
{
    /// <summary>
    /// 门面静态事件 <see cref="GameApp.Localization.onLanguageChanged"/> 的中继契约：派发读的是回调那一刻的订阅表，而不是中继挂上那一刻的委托快照。
    /// </summary>
    /// <remarks>
    /// 游戏侧的订阅几乎都发生在服务就绪之后（窗口 <c>OnEnable</c>）。中继若挂的是初始化那一刻的快照， <br />
    /// 之后再订阅的回调永远收不到语言变更、摘除也摘不掉——两件事都不报错，只会让界面停在旧语言上。 <br />
    /// 夹具把探针处理器装进门面并在用例结束时还原，不留下跨用例的静态状态。
    /// </remarks>
    [TestFixture]
    public sealed class LocalizationServiceEventTests
    {
        private static readonly Language English = Language.English;
        private static readonly Language Chinese = Language.ChineseSimplified;

        private readonly List<Language> _received = new List<Language>();
        private ILocalizationService _savedFacadeHandler;
        private L10nProbeHandler _handler;
        private DefaultDebuggerBackend _debugger;

        [SetUp]
        public void SetUp()
        {
            _savedFacadeHandler = LocalizationService.Internal_PeekHandler();
            _handler = new L10nProbeHandler().PinnedTo(English);
            ((IServiceLifecycle)_handler).Initialize();
            _handler.Languages = new List<Language> { English, Chinese };
            _handler.Strings["ui.title"] = new List<string> { "Title", "标题" };
            LocalizationService.Internal_UseHandler(_handler);

            _debugger = new DefaultDebuggerBackend();
            ((IServiceLifecycle)_debugger).Initialize();

            // 首启那一轮语言落实先走完：此后每次切换只派发一次，断言不必再扣掉首启那一次
            _ = _handler.EntryCount;
        }

        [TearDown]
        public void TearDown()
        {
            LocalizationService.Internal_NotifyHandlerShuttingDown(_handler);
            LocalizationService.Internal_UseHandler(_savedFacadeHandler);
            ((IServiceLifecycle)_debugger)?.Destroy();
            _debugger = null;
            ((IServiceLifecycle)_handler)?.Destroy();
            _handler = null;
            _received.Clear();
        }

        /// <summary>
        /// 把处理器接到门面上：等价于容器内 <c>OnInit</c> 经钩子完成的中继挂接。
        /// </summary>
        private void AttachHandler() => LocalizationService.Internal_NotifyHandlerInitialized(_handler);

        private void OnLanguageChanged(Language language) => _received.Add(language);

        #region 订阅表 [SUBSCRIPTION LIST]

        [Test]
        public void Subscriber_RegisteredAfterHandlerInitialization_ReceivesLanguageChanges()
        {
            AttachHandler();

            // 服务就绪之后才订阅：游戏侧窗口 OnEnable 的真实时序
            GameApp.Localization.onLanguageChanged += OnLanguageChanged;
            _handler.ChangeLanguage(Chinese);

            CollectionAssert.AreEqual(new[] { Chinese }, _received, "就绪后订阅的回调必须收得到语言变更");
        }

        [Test]
        public void Subscriber_UnsubscribedAfterHandlerInitialization_IsNotRaisedAgain()
        {
            AttachHandler();
            GameApp.Localization.onLanguageChanged += OnLanguageChanged;
            _handler.ChangeLanguage(Chinese);
            GameApp.Localization.onLanguageChanged -= OnLanguageChanged;

            _handler.ChangeLanguage(English);

            Assert.AreEqual(1, _received.Count, "摘除之后不得再被调用");
        }

        [Test]
        public void HandlerShutdown_DetachesTheRelay()
        {
            AttachHandler();
            Action<Language> staticSubscriber = OnLanguageChanged;
            LocalizationService.onLanguageChanged += staticSubscriber;
            try
            {
                LocalizationService.Internal_NotifyHandlerShuttingDown(_handler);

                _handler.ChangeLanguage(Chinese);

                Assert.IsEmpty(_received, "处理器收尾后不再向门面静态事件派发");
            }
            finally
            {
                LocalizationService.onLanguageChanged -= staticSubscriber;
            }
        }

        #endregion

        #region 订阅者隔离 [SUBSCRIBER ISOLATION]

        [Test]
        public void FacadeSubscriber_Throws_OthersAreStillNotified_AndTheCallerDoesNotSeeIt()
        {
            AttachHandler();
            var seen = new List<Language>();
            Action<Language> bomb = _ => throw new InvalidOperationException("facade subscriber exploded");
            GameApp.Localization.onLanguageChanged += bomb;
            GameApp.Localization.onLanguageChanged += seen.Add;
            UtfLogExpect.Error(); // 抛异常的订阅者记一条 Error

            Assert.DoesNotThrow(() => _handler.ChangeLanguage(Chinese), "订阅者抛异常不得冒泡到触发切换的调用");

            CollectionAssert.AreEqual(new[] { Chinese }, seen, "抛异常的订阅者不得打断排在后面的订阅者");
        }

        #endregion
    }
}
