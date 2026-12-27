using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using Moirai.Atropos.Localization;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UObject = UnityEngine.Object;
using static Moirai.Atropos.LogSink;

namespace Service.Localization
{
    /// <summary>
    /// 本地化商业化加固测试：数据未就绪时的本地化器静默延迟、缺译告警、格式化文化跟随游戏语言。
    /// </summary>
    /// <remarks>后端级用例直接构造桩数据源（复用 <see cref="L10nProbeHandler"/>）； <br />
    /// 外观级用例走生成的 <c>Internal_PeekHandler()</c> / <c>Internal_UseHandler(next)</c> 换入换出，不反射私有字段，也不污染跨夹具的静态状态。</remarks>
    [TestFixture]
    public sealed class LocalizationServiceHardeningTests
    {
        private static readonly Language English = Language.English;
        private static readonly Language Chinese = Language.ChineseSimplified;

        private L10nProbeHandler _handler;
        private ILocalizationService _originalFacadeHandler;
        private GameObject _gameObject;
        private List<(ELogLevel, string)> _logs;
        private Action<ELogLevel, string, Exception> _logCallback;

        [SetUp]
        public void SetUp()
        {
            // 探针的首启语言由夹具钉在批内首列的英语
            _handler = new L10nProbeHandler().PinnedTo(English);
            ((IServiceLifecycle)_handler).Initialize();
            _originalFacadeHandler = LocalizationService.Internal_PeekHandler();

            _logs = new List<(ELogLevel, string)>();
            _logCallback = (level, message, _) => _logs.Add((level, message));
            LogUtility.onMessageLogged += _logCallback;
        }

        [TearDown]
        public void TearDown()
        {
            LogUtility.onMessageLogged -= _logCallback;

            if (_gameObject != null)
            {
                UObject.DestroyImmediate(_gameObject);
                _gameObject = null;
            }

            LocalizationService.Internal_UseHandler(_originalFacadeHandler);
            _originalFacadeHandler = null;

            ((IServiceLifecycle)_handler)?.Destroy();
            _handler = null;
        }

        [OneTimeTearDown]
        public void CleanupTempFolder()
        {
            DeleteTempFolder();
        }

        /// <summary>
        /// 删除临时资产目录 <c>Assets/Temp/L10nHardeningTests</c> 及其 .meta；<c>Assets/Temp</c> 清空后一并删除。
        /// </summary>
        /// <remarks>Test Framework 清场后文件夹与 <c>Assets/Temp.meta</c> 不会自己消失，留下会变成未跟踪文件。</remarks>
        private static void DeleteTempFolder()
        {
            const string folderPath = "Assets/Temp/L10nHardeningTests";
            if (UnityEditor.AssetDatabase.IsValidFolder(folderPath))
            {
                UnityEditor.AssetDatabase.DeleteAsset(folderPath);
            }

            UnityEditor.FileUtil.DeleteFileOrDirectory(folderPath);
            UnityEditor.FileUtil.DeleteFileOrDirectory(folderPath + ".meta");

            var tempFolder = System.IO.Path.Combine(UnityEngine.Application.dataPath, "Temp");
            if (!System.IO.Directory.Exists(tempFolder)
                || System.IO.Directory.GetFileSystemEntries(tempFolder).Length > 0)
            {
                return;
            }

            if (UnityEditor.AssetDatabase.IsValidFolder("Assets/Temp"))
            {
                UnityEditor.AssetDatabase.DeleteAsset("Assets/Temp");
            }

            UnityEditor.FileUtil.DeleteFileOrDirectory("Assets/Temp");
            UnityEditor.FileUtil.DeleteFileOrDirectory("Assets/Temp.meta");
            UnityEditor.AssetDatabase.Refresh();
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
        /// 把桩后端装到外观静态位（本用例内外观调用都落到它）。
        /// </summary>
        private void InstallFacadeHandler()
        {
            LocalizationService.Internal_UseHandler(_handler);
        }

        /// <summary>
        /// 统计正文含指定片段的告警条数。
        /// </summary>
        private int CountWarnings(string fragment)
        {
            var count = 0;
            for (var i = 0; i < _logs.Count; i++)
            {
                if (_logs[i].Item1 == ELogLevel.Warning && _logs[i].Item2.Contains(fragment, StringComparison.Ordinal)) count++;
            }

            return count;
        }

        #region 启动静默延迟 [STARTUP DEFERRAL]

        [Test]
        public void IsDataLoaded_ReflectsHandlerStateWithoutTriggeringLoad()
        {
            InstallFacadeHandler();

            Assert.IsFalse(LocalizationService.IsDataLoaded, "未加载时应为 false");
            Assert.AreEqual(0, _handler.LoadCallCount, "IsDataLoaded 不得触发懒加载");

            LoadStrings("ui.title", "Title", "标题");
            Assert.IsTrue(LocalizationService.Has("ui.title"), "触发加载的查询应命中");
            Assert.IsTrue(LocalizationService.IsDataLoaded, "加载成功后应为 true");
        }

        [Test]
        public void IsDataLoaded_NullHandler_ReturnsFalse()
        {
            LocalizationService.Internal_UseHandler(null);
            Assert.IsFalse(LocalizationService.IsDataLoaded);
        }

        /// <summary>
        /// 确保 <c>Assets/Temp/L10nHardeningTests</c> 存在（父级逐级补建），返回路径。
        /// </summary>
        /// <remarks>建完即 Refresh：同帧接着 CreateAsset 时资产库须已登记新文件夹。</remarks>
        private static string EnsureTempFolder()
        {
            if (!UnityEditor.AssetDatabase.IsValidFolder("Assets/Temp"))
            {
                UnityEditor.AssetDatabase.CreateFolder("Assets", "Temp");
                UnityEditor.AssetDatabase.Refresh();
            }
            const string dirPath = "Assets/Temp/L10nHardeningTests";
            if (!UnityEditor.AssetDatabase.IsValidFolder(dirPath))
            {
                UnityEditor.AssetDatabase.CreateFolder("Assets/Temp", "L10nHardeningTests");
                UnityEditor.AssetDatabase.Refresh();
            }
            return dirPath;
        }

        [UnityTest]
        public System.Collections.IEnumerator ImageLocalizer_IndexMode_DefersWhileDataNotReady_ThenInjectsWhenReady()
        {
            InstallFacadeHandler();

            // 临时纹理落盘成资产才有真 GUID；扩展名须 .asset（CreateAsset 不接受 png）
            var textureEn = new Texture2D(2, 2);
            textureEn.SetPixel(0, 0, Color.red);
            textureEn.Apply();
            var textureZh = new Texture2D(2, 2);
            textureZh.SetPixel(0, 0, Color.green);
            textureZh.Apply();
            var enPath = EnsureTempFolder() + "/tex_en.asset";
            var zhPath = EnsureTempFolder() + "/tex_zh.asset";
            try
            {
                UnityEditor.FileUtil.DeleteFileOrDirectory(enPath);
                UnityEditor.FileUtil.DeleteFileOrDirectory(zhPath);
                UnityEditor.AssetDatabase.CreateAsset(textureEn, enPath);
                UnityEditor.AssetDatabase.CreateAsset(textureZh, zhPath);

                _gameObject = new GameObject("L10nImageProbe");
                var rawImage = _gameObject.AddComponent<UnityEngine.UI.RawImage>();
                var localizer = _gameObject.AddComponent<ImageLocalizer>();
                localizer.m_Textures = new[]
                {
                    new AssetReference<Texture> { GUID = UnityEditor.AssetDatabase.AssetPathToGUID(enPath) },
                    new AssetReference<Texture> { GUID = UnityEditor.AssetDatabase.AssetPathToGUID(zhPath) },
                };

                // EditMode 下非 ExecuteInEditMode 组件的 Awake 不执行，Prepare 需手动补齐
                localizer.Internal_Prepare();

                // 数据未就绪：静默推迟，不得注入也不得按缺译处理
                localizer.Localize();
                Assert.IsNull(rawImage.texture, "数据未就绪时不应注入任何内容");
                Assert.AreEqual(0, CountWarnings("is missing"), "数据未就绪时的漏 key 不得按缺译告警");

                // 数据就绪：按当前语言索引注入（编辑态经资产库回退直读）
                LoadStrings("ui.title", "Title", "标题");
                var index = LocalizationService.CurrentLanguageIndex;
                Assert.GreaterOrEqual(index, 0, "首载后当前语言必须落在语言头内");
                Assert.AreEqual(index, LocalizationService.CurrentLanguageIndex);

                localizer.Localize();

                // fire-and-forget 续体下一拍才应用纹理：EditMode 无帧循环，靠 yield 泵一拍
                yield return null;

                var expectedTexture = index == 0
                    ? UnityEditor.AssetDatabase.LoadAssetAtPath<Texture>(enPath)
                    : UnityEditor.AssetDatabase.LoadAssetAtPath<Texture>(zhPath);
                Assert.AreEqual(expectedTexture, rawImage.texture, "就绪后应按当前语言索引注入对应纹理");
            }
            finally
            {
                // CreateAsset 的对象随文件删除，DestroyImmediate 会报「不许销毁资产」
                UnityEditor.FileUtil.DeleteFileOrDirectory(enPath);
                UnityEditor.FileUtil.DeleteFileOrDirectory(zhPath);
                UnityEditor.FileUtil.DeleteFileOrDirectory(enPath + ".meta");
                UnityEditor.FileUtil.DeleteFileOrDirectory(zhPath + ".meta");
            }
        }

        [Test]
        public void AudioLocalizer_IndexMode_DefersWhileDataNotReady_ThenInjectsWhenReady()
        {
            InstallFacadeHandler();

            // 音频同口径：临时 AudioClip 落盘成资产才有真 GUID
            var clipEn = AudioClip.Create("clip_en", 44, 1, 44100, false);
            var clipZh = AudioClip.Create("clip_zh", 44, 1, 44100, false);
            var enPath = EnsureTempFolder() + "/clip_en.asset";
            var zhPath = EnsureTempFolder() + "/clip_zh.asset";
            try
            {
                UnityEditor.FileUtil.DeleteFileOrDirectory(enPath);
                UnityEditor.FileUtil.DeleteFileOrDirectory(zhPath);
                UnityEditor.AssetDatabase.CreateAsset(clipEn, enPath);
                UnityEditor.AssetDatabase.CreateAsset(clipZh, zhPath);

                _gameObject = new GameObject("L10nAudioProbe");
                var audioSource = _gameObject.AddComponent<AudioSource>();
                var localizer = _gameObject.AddComponent<AudioLocalizer>();
                localizer.m_Clips = new[]
                {
                    new AssetReference<AudioClip> { GUID = UnityEditor.AssetDatabase.AssetPathToGUID(enPath) },
                    new AssetReference<AudioClip> { GUID = UnityEditor.AssetDatabase.AssetPathToGUID(zhPath) },
                };

                localizer.Internal_Prepare();

                // 数据未就绪：静默推迟，不得触碰音源
                localizer.Localize();
                Assert.IsNull(audioSource.clip, "数据未就绪时不应注入任何内容");
                Assert.AreEqual(0, CountWarnings("is missing"), "数据未就绪时的漏 key 不得按缺译告警");

                // 数据就绪：按当前语言索引注入（编辑态走资产库回退，再经 AudioClip 直注分支播放）
                LoadStrings("ui.title", "Title", "标题");
                var index = LocalizationService.CurrentLanguageIndex;
                Assert.GreaterOrEqual(index, 0, "首载后当前语言必须落在语言头内");

                localizer.Localize();
                var expectedClip = index == 0
                    ? UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(enPath)
                    : UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(zhPath);
                Assert.AreEqual(expectedClip, audioSource.clip, "就绪后应按当前语言索引注入对应音频");
            }
            finally
            {
                // CreateAsset 的对象随文件删除，DestroyImmediate 会报「不许销毁资产」
                UnityEditor.FileUtil.DeleteFileOrDirectory(enPath);
                UnityEditor.FileUtil.DeleteFileOrDirectory(zhPath);
                UnityEditor.FileUtil.DeleteFileOrDirectory(enPath + ".meta");
                UnityEditor.FileUtil.DeleteFileOrDirectory(zhPath + ".meta");
            }
        }

        #endregion

        #region 缺译告警 [MISSING WARNINGS]

        [Test]
        public void MissingKey_WarnsOncePerKey()
        {
            LoadStrings("ui.title", "Title", "标题");
            _ = _handler.EntryCount; // 完成加载

            var first = _handler.GetTextFromId("ui.missing");
            var second = _handler.GetTextFromId("ui.missing");

            Assert.AreEqual("ui.missing", first);
            Assert.AreEqual("ui.missing", second);
            Assert.AreEqual(1, CountWarnings("'ui.missing' is missing"), "同一 key 只告警一次");
        }

        [Test]
        public void MissingKey_FacadeEntry_WarnsThroughTheInstalledHandler()
        {
            InstallFacadeHandler();
            LoadStrings("ui.title", "Title", "标题");

            Assert.AreEqual("ui.missing", LocalizationService.GetTextFromId("ui.missing"));
            Assert.AreEqual("ui.missing", LocalizationService.GetTextFromId("ui.missing"));

            Assert.AreEqual(1, CountWarnings("'ui.missing' is missing"), "外观入口与后端入口同一套告警");
        }

        [Test]
        public void MissingKey_BlankCurrentLanguage_Warns()
        {
            LoadStrings("ui.title", "Title", null);
            _handler.ChangeLanguage(Chinese);

            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"), "该格留空即缺译");
            Assert.AreEqual(1, CountWarnings("'ui.title' is missing"));
        }

        [Test]
        public void MissingKey_NotWarned_WhenDataNotReady()
        {
            // 桩数据源全空 → 装载失败（报一次错），「查不到」不等于「缺译」
            UtfLogExpect.Error();
            Assert.AreEqual("ui.title", _handler.GetTextFromId("ui.title"));

            Assert.AreEqual(0, CountWarnings("is missing"));
        }

        [Test]
        public void MissingKey_WarningResetsOnShutdown()
        {
            LoadStrings("ui.title", "Title", "标题");
            _ = _handler.EntryCount;

            _ = _handler.GetTextFromId("ui.missing");
            Assert.AreEqual(1, CountWarnings("'ui.missing' is missing"));

            ((IServiceLifecycle)_handler).Destroy();
            ((IServiceLifecycle)_handler).Initialize();
            _ = _handler.GetTextFromId("ui.missing");

            Assert.AreEqual(2, CountWarnings("'ui.missing' is missing"), "已告警的 key 不跨会话存活");
        }

        [Test]
        public void MissingKey_WarningCap_SaturatesWithSingleNotice()
        {
            LoadStrings("ui.title", "Title", "标题");
            _ = _handler.EntryCount;

            const int CAP = 256; // 与引擎 MAX_TRACKED_MISSING_KEYS 对齐
            // 注意：本用例会向日志管道输出 256 条逐 key 告警 + 1 条饱和告警，这是被测特性本身的预期输出
            for (var i = 0; i < CAP + 4; i++)
            {
                _ = _handler.GetTextFromId("miss." + i);
            }

            Assert.AreEqual(CAP, CountWarnings("is missing for language"), "超出容量的 key 不再逐个告警");
            Assert.AreEqual(1, CountWarnings("Missing localization keys exceeded"), "容量饱和只提示一次");
        }

        #endregion

        #region 格式化文化 [FORMAT CULTURE]

        [Test]
        public void Format_UsesGameLanguageCulture_NotDeviceCulture()
        {
            LoadStrings("ui.price", "Price: {0}", "价格：{0}");
            _ = _handler.EntryCount;
            _handler.ChangeLanguage(English);

            var previousCulture = Thread.CurrentThread.CurrentCulture;
            try
            {
                // 设备文化设为德语：不受控的 string.Format 会把 1.5 显示成 "1,5"
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");

                var text = _handler.GetTextFromId("ui.price", new object[] { 1.5 });
                Assert.AreEqual("Price: 1.5", text, "格式化文化必须跟随游戏语言，而非设备文化");
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previousCulture;
            }
        }

        [Test]
        public void FormatCulture_FollowsCurrentLanguage()
        {
            LoadStrings("ui.title", "Title", "标题");
            _ = _handler.EntryCount;

            _handler.ChangeLanguage(Chinese);
            Assert.AreEqual("zh-Hans", _handler.Engine.FormatCulture.Name);

            _handler.ChangeLanguage(English);
            Assert.AreEqual("en", _handler.Engine.FormatCulture.Name);
        }

        [Test]
        public void FormatCulture_UnknownLanguageCode_FallsBackToInvariant()
        {
            var custom = new Language("NotARealCulture", "xx-notreal");
            _handler.Languages = new List<Language> { custom, English };
            _handler.Strings = new Dictionary<string, List<string>>
            {
                ["ui.title"] = new List<string> { "T", "Title" },
            };
            _ = _handler.EntryCount;

            _handler.ChangeLanguage(custom);

            Assert.AreEqual(CultureInfo.InvariantCulture, _handler.Engine.FormatCulture,
                "无法解析为 CultureInfo 的语言 Code 必须回落不变文化");
        }

        #endregion
    }
}
