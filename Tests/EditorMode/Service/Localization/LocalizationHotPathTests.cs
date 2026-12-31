using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Localization;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using UObject = UnityEngine.Object;
using static Moirai.Atropos.LogSink;

namespace Service.Localization
{
    /// <summary>热路径契约：注册去重集合与列表的并进退一致性、重注入的池化快照遍历语义、单趟取值 <c>TryGetTextFromId</c>、 <br />
    /// 空白格在两条取值入口上的口径分叉（露 key / 给 null）与注入器载荷类型派发。</summary>。
    /// <remarks>锁的是只有改坏内部容器才暴露的失效（快照遍历期间集合被改动、HashSet 与 List 失同步）；0-GC 在编辑器 Mono 下不可计量（分配计数器恒 0），不在本夹具断言。</remarks>
    [TestFixture]
    public sealed class LocalizationHotPathTests
    {
        private static readonly Language English = Language.English;
        private static readonly Language Chinese = Language.ChineseSimplified;

        private L10nProbeHandler _handler;
        private ILocalizationService _originalFacadeHandler;
        private GameObject _container;
        private List<(ELogLevel, string)> _logs;
        private Action<ELogLevel, string, Exception> _logCallback;

        [SetUp]
        public void SetUp()
        {
            // 探针的首启语言由夹具钉在批内首列的英语
            _handler = new L10nProbeHandler().PinnedTo(English);
            ((IServiceLifecycle)_handler).Initialize();
            _originalFacadeHandler = LocalizationService.Internal_PeekBackend();

            _logs = new List<(ELogLevel, string)>();
            _logCallback = (level, message, _) => _logs.Add((level, message));
            LogUtility.onMessageLogged += _logCallback;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= _logCallback;

            if (_container != null)
            {
                UObject.DestroyImmediate(_container);
                _container = null;
            }

            LocalizationService.Internal_UseBackend(_originalFacadeHandler);
            _originalFacadeHandler = null;

            ((IServiceLifecycle)_handler)?.Destroy();
            _handler = null;
        }

        private void LoadStrings(string key, string english, string chinese)
        {
            _handler.Languages = new List<Language> { English, Chinese };
            _handler.Strings = new Dictionary<string, List<string>>
            {
                [key] = new List<string> { english, chinese },
            };
        }

        /// <summary>
        /// 装载批并完成首启语言解析，返回切换目标语言（与当前语言相异）。
        /// </summary>
        private Language LoadAndResolveTargetLanguage()
        {
            LoadStrings("ui.title", "Title", "标题");
            _ = _handler.EntryCount; // 触发懒加载 + 首启语言落位
            var current = _handler.CurrentLanguage;
            return current == English ? Chinese : English;
        }

        /// <summary>
        /// 装载「中文格留空」的批并切到中文：空白格与缺失格在取值口径上必须同形。
        /// </summary>
        private void LoadBlankChineseCellAndSwitchToChinese()
        {
            LoadStrings("ui.title", "Title", null);
            _ = _handler.EntryCount;
            _handler.ChangeLanguage(Chinese);
        }

        private L10nProbeLocalizer NewProbe(string name)
        {
            _container ??= new GameObject(nameof(LocalizationHotPathTests));
            return _container.AddComponent<L10nProbeLocalizer>();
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

        #region 注册表并进退 [REGISTRY LOCKSTEP]

        [Test]
        public void RemoveThenAddSameInstance_RegistersAgainAndInjectsOnce()
        {
            var target = LoadAndResolveTargetLanguage();
            var localizer = NewProbe(nameof(RemoveThenAddSameInstance_RegistersAgainAndInjectsOnce));

            _handler.AddLocalizer(localizer);
            _handler.RemoveLocalizer(localizer);
            // 摘除后再注册：去重集合与列表必须同步放行（失同步会表现为「永不再注入」）
            _handler.AddLocalizer(localizer);

            _handler.ChangeLanguage(target);

            Assert.AreEqual(1, localizer.LocalizeCount, "摘除后重注册的实例必须重新参与注入");
        }

        [Test]
        public void Reinject_RemoveDuringIteration_SnapshotStillInjectsLaterLocalizers()
        {
            var target = LoadAndResolveTargetLanguage();
            var remover = NewProbe("remover");
            var victim = NewProbe("victim");
            var tail = NewProbe("tail");

            // remover 在本轮注入回调里摘除 victim：快照遍历下 victim 与 tail 本轮都必须被注入
            remover.OnLocalized = () => _handler.RemoveLocalizer(victim);
            _handler.AddLocalizer(remover);
            _handler.AddLocalizer(victim);
            _handler.AddLocalizer(tail);

            _handler.ChangeLanguage(target);

            Assert.AreEqual(1, victim.LocalizeCount, "遍历中途被摘除的实例本轮仍按快照注入（与 ToArray 语义一致）");
            Assert.AreEqual(1, tail.LocalizeCount, "中途摘除不得让后续本地化器被跳过");

            // 第二轮：victim 已不在注册表，remover 与 tail 照常
            var next = target == English ? Chinese : English;
            _handler.ChangeLanguage(next);

            Assert.AreEqual(1, victim.LocalizeCount, "摘除后不再注入");
            Assert.AreEqual(2, remover.LocalizeCount);
            Assert.AreEqual(2, tail.LocalizeCount);
        }

        #endregion

        #region 单趟取值 [TRY-GET QUERIES]

        [Test]
        public void TryGetTextFromId_Hit_ReturnsText()
        {
            LoadAndResolveTargetLanguage();

            Assert.IsTrue(_handler.TryGetTextFromId("ui.title", out var text));
            Assert.AreEqual(_handler.CurrentLanguage == English ? "Title" : "标题", text, "命中时给译文，缺译才轮到露 key");
        }

        #endregion

        #region 空白格取值口径与载荷派发 [BLANK-CELL QUERY POLICY AND PAYLOAD DISPATCH]

        [Test]
        public void BlankCell_GetTextFromIdExposesKey_TryGetGivesNull()
        {
            LoadBlankChineseCellAndSwitchToChinese();

            // 同一张空白格在两条入口上的口径分叉：展示用的 GetTextFromId 露 key，
            // 资源模式用的 TryGet 判 false —— 后者绝不能把 ID 当 location 去加载。
            // 缺译 Warning 每 key 只打一次，故两条查询合起来只期望一条。
            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"), "缺译即露 key");
            Assert.IsFalse(_handler.TryGetTextFromId("ui.title", out var location), "空白格即无 location");
            Assert.IsNull(location);
            Assert.AreEqual(1, CountWarnings("'ui.title' is missing"));

            // 本用例锁的是后端侧两条入口的口径；TextLocalizer 展示接的是哪一条锁不到——
            // Apply 在非播放态于查询之前就早退，要锁那一步得开 PlayMode 夹具
        }

        #endregion

        #region 标记查询 [MARKER QUERIES]

        #endregion
    }
}
