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
    /// 门面静态事件 <see cref="LocalizationService.onLanguageChanged"/> 的中继契约：派发读的是回调那一刻的订阅表，而不是中继挂上那一刻的委托快照。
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
        private void AttachHandler() => LocalizationService.Internal_NotifyHandlerInitialized(_handler, _debugger);

        private void OnLanguageChanged(Language language) => _received.Add(language);

        #region 订阅表 [SUBSCRIPTION LIST]

        [Test]
        public void Subscriber_RegisteredAfterHandlerInitialization_ReceivesLanguageChanges()
        {
            AttachHandler();

            // 服务就绪之后才订阅：游戏侧窗口 OnEnable 的真实时序
            LocalizationService.onLanguageChanged += OnLanguageChanged;
            _handler.ChangeLanguage(Chinese);

            CollectionAssert.AreEqual(new[] { Chinese }, _received, "就绪后订阅的回调必须收得到语言变更");
        }

        [Test]
        public void Subscriber_CallbackReadsTheNewLanguageThroughTheFacade()
        {
            AttachHandler();
            var seen = new List<string>();
            LocalizationService.onLanguageChanged += _ => seen.Add(LocalizationService.GetTextFromId("ui.title"));

            _handler.ChangeLanguage(Chinese);

            CollectionAssert.AreEqual(new[] { "标题" }, seen, "回调里经门面取文本必须已是新语言");
        }

        [Test]
        public void Subscriber_UnsubscribedAfterHandlerInitialization_IsNotRaisedAgain()
        {
            AttachHandler();
            LocalizationService.onLanguageChanged += OnLanguageChanged;
            _handler.ChangeLanguage(Chinese);
            LocalizationService.onLanguageChanged -= OnLanguageChanged;

            _handler.ChangeLanguage(English);

            Assert.AreEqual(1, _received.Count, "摘除之后不得再被调用");
        }

        [Test]
        public void Subscriber_RegisteredBeforeHandlerInitialization_CanStillUnsubscribeAfterwards()
        {
            // 先订阅、后初始化：中继若存的是订阅表快照，之后摘除摘的是门面的表，快照里的那一份还在
            LocalizationService.onLanguageChanged += OnLanguageChanged;
            AttachHandler();
            LocalizationService.onLanguageChanged -= OnLanguageChanged;

            _handler.ChangeLanguage(Chinese);

            Assert.IsEmpty(_received, "初始化前订阅、初始化后摘除的回调不得残留");
        }

        [Test]
        public void HandlerShutdown_DetachesTheRelay()
        {
            AttachHandler();
            LocalizationService.onLanguageChanged += OnLanguageChanged;
            LocalizationService.Internal_NotifyHandlerShuttingDown(_handler);

            _handler.ChangeLanguage(Chinese);

            Assert.IsEmpty(_received, "处理器收尾后不再向门面派发");
        }

        #endregion

        #region 订阅者隔离 [SUBSCRIBER ISOLATION]

        [Test]
        public void FacadeSubscriber_Throws_OthersAreStillNotified_AndTheCallerDoesNotSeeIt()
        {
            AttachHandler();
            var seen = new List<Language>();
            Action<Language> bomb = _ => throw new InvalidOperationException("facade subscriber exploded");
            LocalizationService.onLanguageChanged += bomb;
            LocalizationService.onLanguageChanged += seen.Add;
            UtfLogExpect.Error(); // 抛异常的订阅者记一条 Error

            Assert.DoesNotThrow(() => _handler.ChangeLanguage(Chinese), "订阅者抛异常不得冒泡到触发切换的调用");

            CollectionAssert.AreEqual(new[] { Chinese }, seen, "抛异常的订阅者不得打断排在后面的订阅者");
        }

        [Test]
        public void HandlerSubscriber_Throws_OthersAreStillNotified()
        {
            // 直接挂在处理器事件上的订阅者同样隔离：让它排在门面中继之前，抛异常后中继与后面的订阅者都得照常收到
            var seen = new List<Language>();
            Action<Language> bomb = _ => throw new InvalidOperationException("handler subscriber exploded");
            _handler.onLanguageChanged += bomb;
            AttachHandler();
            LocalizationService.onLanguageChanged += OnLanguageChanged;
            _handler.onLanguageChanged += seen.Add;
            UtfLogExpect.Error(); // 抛异常的订阅者记一条 Error

            Assert.DoesNotThrow(() => _handler.ChangeLanguage(Chinese), "处理器事件的订阅者抛异常不得冒泡到触发切换的调用");

            CollectionAssert.AreEqual(new[] { Chinese }, seen, "抛异常的订阅者不得打断排在后面的订阅者");
            CollectionAssert.AreEqual(new[] { Chinese }, _received, "门面中继照样收到广播");
        }

        #endregion
    }
}
