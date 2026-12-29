using System;
using System.Collections.Generic;
using System.Linq;
using Moirai.Atropos;
using Moirai.Atropos.ConfigTable;
using Moirai.Atropos.Localization;
using NUnit.Framework;
using static Moirai.Atropos.LogSink;

namespace Service.Localization
{
    /// <summary>
    /// 编辑器预览解析的门禁：预览走与运行期同一套存储与解析，且「没这条」与「这格没翻」分得开。
    /// </summary>
    /// <remarks>预览不把缺译伪装成 ID——组件预览要能说出「这一格没翻」，才谈得上拿译文当地址去查资产；要露 ID 的调用方（<c>Localize</c> 标记）按状态自己决定。</remarks>
    public sealed class LocalizationPreviewTests
    {
        private List<(ELogLevel, string)> _logs;
        private Action<ELogLevel, string, Exception> _logCallback;

        [SetUp]
        public void SetUp()
        {
            _logs = new List<(ELogLevel, string)>();
            _logCallback = (level, message, _) => _logs.Add((level, message));
            LogUtility.onMessageLogged += _logCallback;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= _logCallback;

            // 预览存储是静态缓存：用完就丢，别把这一格读到的表带给下一条用例
            LocalizationService.InvalidateEditorPreview();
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

        [Test]
        public void UnknownId_ResolvesAsMissingId_WithoutExposingTheKey()
        {
            // 能力探测：MissingId 分档的前提是预览管线就绪——宿主工程有可读的表且预览语言可用。
            // 表/语言缺失时任何 ID 都解析为 Unavailable，本格无从验证「没这条」的分档语义。
            // 恢复条件：宿主工程配置可读的本地化表且预览语言可用（与同文件正向用例同一门禁）。
            if (FirstDirectReadKey() == null)
            {
                Assert.Ignore("工程里没有可直读的多语言表，预览解析恒为 Unavailable。");
                return;
            }

            var probe = LocalizationService.ResolvePreviewText(FirstDirectReadKey(), out _, out _);
            if (probe == EPreviewResolveStatus.Unavailable)
            {
                Assert.Ignore("预览语言未自报或表未就绪，任何 ID 均解析为 Unavailable，MissingId 分档无从验证。");
                return;
            }

            // 未解析时必须给 null，而不是把 key 当译文回给调用方
            var status = LocalizationService.ResolvePreviewText("__no_such_localization_key__", out var text, out _);
            Assert.AreEqual(EPreviewResolveStatus.MissingId, status);
            Assert.IsNull(text);
        }

        /// <summary>
        /// 分档门禁：表内无此 ID 与该语言留空必须是两档，文案也不许再合并成一句。
        /// </summary>
        [Test]
        public void DescribeUnresolvedPreview_SplitsMissingIdFromBlankCell()
        {
            var missing = LocalizerBase.DescribeUnresolvedPreview("ui.ok", EPreviewResolveStatus.MissingId);
            var blank = LocalizerBase.DescribeUnresolvedPreview("ui.ok", EPreviewResolveStatus.BlankCell);
            var unavailable = LocalizerBase.DescribeUnresolvedPreview("ui.ok", EPreviewResolveStatus.Unavailable);

            StringAssert.Contains("表内无此 ID", missing);
            StringAssert.DoesNotContain("留空", missing);

            StringAssert.Contains("留空", blank);
            StringAssert.DoesNotContain("表内无此 ID", blank);

            StringAssert.Contains("未就绪", unavailable);
            Assert.AreNotEqual(missing, blank);
        }

        /// <summary>
        /// 预览只读：PeekText 不得把编辑器自身的重复查询算进缺译告警。
        /// </summary>
        [Test]
        public void PeekText_Miss_DoesNotWarnOnMissingKey()
        {
            var handler = new L10nProbeHandler().PinnedTo(Language.English);
            ((IServiceLifecycle)handler).Initialize();
            try
            {
                handler.Languages = new List<Language> { Language.English, Language.ChineseSimplified };
                handler.Strings = new Dictionary<string, List<string>>
                {
                    ["preview.peek"] = new List<string> { null, "预览" },
                };
                _ = handler.EntryCount;

                Assert.IsNull(handler.Engine.PeekText("preview.peek", Language.English));
                Assert.AreEqual(0, CountWarnings("is missing"), "PeekText 不按缺译告警");

                // 对照：走正式取文路径才告警——证明上面的 0 不是夹具根本没计数能力
                handler.GetTextFromId("__peek_contrast_missing__");
                Assert.AreEqual(1, CountWarnings("is missing"));
            }
            finally
            {
                ((IServiceLifecycle)handler).Destroy();
            }
        }

        /// <summary>
        /// 编辑器直读的第一条词条 key（任一语言列）；工程里没有可直读的多语言表时为 <c>null</c>。
        /// </summary>
        private static string FirstDirectReadKey()
        {
            var codes = ConfigTableService.GetLocalizationLanguageCodesForEditor();
            for (var i = 0; i < codes.Count; i++)
            {
                var column = GameApp.ConfigTable.GetLocalizedStringsByLanguageForEditor(codes[i]);
                if (column == null || column.Count == 0) continue;

                foreach (var key in column.Keys)
                {
                    return key;
                }
            }

            return null;
        }
    }
}
