using System;
using System.Collections.Generic;
using System.IO;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Moirai.Atropos.LogSink;

namespace Service.Save
{
    /// <summary>
    /// 截图与元数据镜像测试：sidecar 命名、缩略图尺寸计算、盒式降采样、PNG 编码回读、sidecar 落盘/级联删除、元数据合并语义与回读、截图完成事件派发、非运行态降级。
    /// </summary>
    /// <remarks>
    /// 捕获核心经像素源注入在 EditMode 主线程直测（Texture2D/ImageConversion 为纯 CPU 路径）； <br />
    /// 截图运行态编排（帧末等待/屏幕捕获）不在 EditMode 覆盖范围内。
    /// </remarks>
    public class SaveScreenshotTests
    {
        [Serializable]
        private sealed class SaveData
        {
            public int Gold;
        }

        private const string TestFolder = "Slots";

        private PlainSaveBackend _handler;
        private string _rootPath;
        private List<(ELogLevel Level, string Message)> _capturedLogs;
        private List<SaveScreenshotEvent> _screenshotEvents;

        [SetUp]
        public void SetUp()
        {
            _handler = new PlainSaveBackend();
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-screenshot-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_rootPath);
            SaveBackend.s_OverrideBasePath = _rootPath;

            _capturedLogs = new List<(ELogLevel, string)>();
            LogUtility.onMessageLogged += CaptureLog;

            _screenshotEvents = new List<SaveScreenshotEvent>();
            EventBus.Subscribe<SaveScreenshotEvent>(OnScreenshotCapturedBusBridge);
        }

        [TearDown]
        public void TearDown()
        {
            EventBus.Unsubscribe<SaveScreenshotEvent>(OnScreenshotCapturedBusBridge);
            LogUtility.onMessageLogged -= CaptureLog;
            SaveBackend.s_OverrideBasePath = null;
            SetFacadeHandler(null);
            try
            {
                if (Directory.Exists(_rootPath))
                {
                    Directory.Delete(_rootPath, true);
                }
            }
            catch (IOException)
            {
                // 临时目录清理失败不影响测试结论
            }
        }

        private void CaptureLog(ELogLevel level, string message, Exception exception)
        {
            _capturedLogs.Add((level, message));
        }

        private void OnScreenshotCaptured(SaveScreenshotEvent evt) => _screenshotEvents.Add(evt);

        /// <summary>
        /// 直设外观处理器（生成的 Handler 属性 setter 拒绝 null，降级注入走 <c>Internal_UseBackend</c>）。
        /// </summary>
        private static void SetFacadeHandler(SaveBackend handler) => SaveService.Internal_UseBackend(handler);


        #region 命名 [NAMING]
        #endregion

        #region 尺寸计算 [SIZING]
        #endregion

        #region 降采样 [DOWNSAMPLE]
        #endregion

        #region PNG 编码 [PNG ENCODE]

        /// <summary>
        /// 构造渐变测试像素源。
        /// </summary>
        private static Color32[] BuildGradientPixels(int width, int height)
        {
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    pixels[y * width + x] = new Color32((byte)(x * 16), (byte)(y * 16), 128, 255);
                }
            }

            return pixels;
        }

        #endregion

        #region sidecar 落盘与级联 [SIDECAR IO]

        [Test]
        public void WriteScreenshot_PersistsSidecarBytes()
        {
            SavePaths paths = SavePathResolver.ResolveSavePaths("slot7", TestFolder);
            _handler.SaveBlock(new SaveData { Gold = 1 }, "slot7", SaveServiceDefaults.MAIN_BLOCK_KEY, TestFolder, SaveBackendIds.JSON, 1);

            byte[] png = SaveScreenshotUtility.EncodeThumbnailPng(BuildGradientPixels(4, 4), 4, 4, 4, out _, out _);
            _handler.WriteScreenshot(paths, png);

            string screenshotPath = SaveBackend.ResolveScreenshotPath(paths);
            Assert.IsTrue(File.Exists(screenshotPath));
            CollectionAssert.AreEqual(png, File.ReadAllBytes(screenshotPath));
            StringAssert.EndsWith("slot7.screenshot.png", screenshotPath);
        }

        [Test]
        public void DeleteSave_CascadesScreenshotSidecar()
        {
            SavePaths paths = SavePathResolver.ResolveSavePaths("slot8", TestFolder);
            _handler.SaveBlock(new SaveData { Gold = 1 }, "slot8", SaveServiceDefaults.MAIN_BLOCK_KEY, TestFolder, SaveBackendIds.JSON, 1);
            _handler.WriteScreenshot(paths, SaveScreenshotUtility.EncodeThumbnailPng(BuildGradientPixels(2, 2), 2, 2, 2, out _, out _));

            string screenshotPath = SaveBackend.ResolveScreenshotPath(paths);
            Assert.IsTrue(File.Exists(paths.SaveFilePath));
            Assert.IsTrue(File.Exists(screenshotPath));

            _handler.DeleteSave("slot8", TestFolder);
            Assert.IsFalse(File.Exists(paths.SaveFilePath));
            Assert.IsFalse(File.Exists(screenshotPath));
        }

        #endregion

        #region 元数据镜像 [METADATA MIRROR]
        #endregion

        #region 事件与降级 [EVENT / FALLBACK]
        [Test]
        public void CaptureScreenshotAsync_WhenHandlerMissing_AccessorThrowsInvalidOperation()
        {
            // 处理器未就绪即服务未绑定：访问器 fail-fast 抛 InvalidOperationException，不得静默降级
            Assert.Throws<System.InvalidOperationException>(
                () => GameApp.Save.CaptureScreenshotAsync("slot11", TestFolder));
            Assert.AreEqual(0, _screenshotEvents.Count);
        }
        #endregion

	private void OnScreenshotCapturedBusBridge(in SaveScreenshotEvent e) => OnScreenshotCaptured(e);
    }
}
