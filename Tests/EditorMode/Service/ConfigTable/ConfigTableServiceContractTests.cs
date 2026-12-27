using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Moirai.Atropos;
using Moirai.Atropos.ConfigTable;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;
using static Moirai.Atropos.LogSink;

namespace Service.ConfigTable
{
    /// <summary>
    /// <see cref="ConfigTableService"/> 外观与默认后端的契约测试。
    /// </summary>
    /// <remarks>
    /// 钉四件事：外观在无后端时的降级值、默认后端不提供任何能力、外观按能力接口协商转发、服务契约声明的存在性。 <br />
    /// 带能力的后端用 <see cref="ConfigTableCapabilityStub"/> 造；它不标 <c>[Serializable]</c>，且测试程序集被 Provider 目录排除，不进设置资产的下拉框。
    /// </remarks>
    [TestFixture]
    public sealed class ConfigTableServiceContractTests
    {
        private IConfigTableService _savedHandler;

        [SetUp]
        public void SetUp()
        {
            _savedHandler = ConfigTableService.Internal_PeekHandler();
            ConfigTableService.Internal_UseHandler(null);
        }

        [TearDown]
        public void TearDown()
        {
            // 还原外观处理器必须放 finally：本夹具 TearDown 前无其他清理步骤，但 try/finally 形态
            // 保证未来往 TearDown 前插步骤时，null 后端不会被断言异常泄漏给后续用例
            try
            {
            }
            finally
            {
                ConfigTableService.Internal_UseHandler(_savedHandler);
            }
        }

        #region 无后端时的降级值 [DEGRADED VALUES]

        [Test]
        public void NoHandler_GetUIWindowLocation_ReturnsNull()
        {
            Assert.IsNull(ConfigTableService.GetUIWindowLocation("any"));
        }

        [Test]
        public void NoHandler_LoadSpriteByID_ReturnsNullSprite()
        {
            Sprite sprite = ConfigTableService.LoadSpriteByID("any").GetAwaiter().GetResult();

            Assert.IsNull(sprite);
        }

        /// <summary>
        /// 未注册后端时，编辑器直读退到 Settings 里配置的那份实例（不装进容器、不初始化）。
        /// </summary>
        /// <remarks>配置的后端因工程而异（ Luban 处理器或兜底后端），断言只钉「与配置的那份一致」；语言自报在任何情况下都不得为 <c>null</c>。</remarks>
        [Test]
        public void NoHandler_EditorDirectRead_FallsBackToTheConfiguredHandler()
        {
            var configured = ConfigTableSettingsPolicy.ConfiguredHandler as IConfigTableLocalizationCapability;
            var expected = configured?.GetLocalizationLanguageCodes() ?? Array.Empty<string>();

            IReadOnlyList<string> codes = ConfigTableService.GetLocalizationLanguageCodesForEditor();

            Assert.IsNotNull(codes, "未就绪时必须回空列表，不得回 null（调用方直接遍历）。");
            CollectionAssert.AreEqual(expected, codes, "未注册后端时直读的是 Settings 里配置的后端");

            if (codes.Count > 0)
            {
                Assert.IsNotNull(ConfigTableService.GetLocalizedStringsByLanguageForEditor(codes[0]), "自报过的语言取得到列");
            }

            Assert.IsNull(ConfigTableService.GetLocalizedStringsByLanguageForEditor("__no_such_language__"), "没自报过的语言取不到列");
        }

        #endregion

        #region 默认后端 [DEFAULT BACKEND]

        /// <summary>
        /// 兜底后端不实现任何能力接口：消费方各自按能力协商降级，它自己不再有「报错返回空」的方法。
        /// </summary>
        [Test]
        public void DefaultBackend_ProvidesNoCapability()
        {
            IConfigTableService contract = new DefaultConfigTableBackend();

            Assert.IsFalse(contract is IConfigTableLocalizationCapability);
            Assert.IsFalse(contract is IConfigTableUIWindowCapability);
            Assert.IsFalse(contract is IConfigTableSpriteCapability);
        }

        [Test]
        public void DefaultBackend_EditorDirectRead_IsEmptyAndNull()
        {
            InstallDefaultHandler();

            Assert.IsEmpty(ConfigTableService.GetLocalizationLanguageCodesForEditor());
            Assert.IsNull(ConfigTableService.GetLocalizedStringsByLanguageForEditor("en"));
        }

        #endregion

        #region 能力协商 [CAPABILITY NEGOTIATION]

        [Test]
        public void SpriteCapability_IsForwardedToTheBackend()
        {
            var stub = ConfigTableCapabilityStub.CreateBilingual();
            var texture = new Texture2D(2, 2);
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, 2f, 2f), Vector2.zero);
            stub.Sprite = sprite;
            ConfigTableService.Internal_UseHandler(stub);

            try
            {
                Sprite loaded = ConfigTableService.LoadSpriteByID("icon.sword").GetAwaiter().GetResult();

                Assert.AreSame(sprite, loaded);
                Assert.AreEqual(1, stub.SpriteLoadCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void WindowCapability_ResolvesKnownIds_LeavesUnknownOnesNull()
        {
            var stub = ConfigTableCapabilityStub.CreateBilingual();
            ConfigTableService.Internal_UseHandler(stub);

            Assert.AreEqual("Assets/UI/MainWindow.prefab", ConfigTableService.GetUIWindowLocation("MainWindow"));
            Assert.IsNull(ConfigTableService.GetUIWindowLocation("__no_such_window__"), "表内没有的窗口回 null，由开窗协调器回退窗口自身地址");
            Assert.AreEqual(2, stub.WindowResolveCount);
        }

        /// <summary>
        /// 能力缺失只提示一次（每种能力一条），带能力的后端接管后闸门复位。
        /// </summary>
        /// <remarks>逐调用刷屏会让未转表的工程每开一个窗口、每加载一个图标都报一条，把真正有用的日志淹掉。</remarks>
        [Test]
        public void MissingCapability_HintsOncePerCapability_AndResetsWhenACapableBackendTakesOver()
        {
            // 先让带能力的后端走一趟成功路径：闸门复位，断言不依赖前序用例留下的闸门状态
            ConfigTableService.Internal_UseHandler(ConfigTableCapabilityStub.CreateBilingual());
            _ = ConfigTableService.LoadSpriteByID("icon.sword").GetAwaiter().GetResult();
            Assert.IsNotNull(ConfigTableService.GetUIWindowLocation("MainWindow"));

            InstallDefaultHandler();
            using (LogCapture capture = new LogCapture())
            {
                for (var i = 0; i < 2; i++)
                {
                    Assert.IsNull(ConfigTableService.LoadSpriteByID("icon.sword").GetAwaiter().GetResult());
                    Assert.IsNull(ConfigTableService.GetUIWindowLocation("MainWindow"));
                }

                Assert.AreEqual(2, capture.Count(ELogLevel.Warning, "provides no"),
                    "图标与窗口地址各提示一次，重复调用不再刷");
            }
        }

        [Test]
        public void LocalizationCapability_IsExposedForEditorDirectRead()
        {
            var stub = ConfigTableCapabilityStub.CreateBilingual();
            ConfigTableService.Internal_UseHandler(stub);

            CollectionAssert.AreEqual(new[] { "en", "zh-Hans" }, ConfigTableService.GetLocalizationLanguageCodesForEditor());
            Assert.AreEqual("标题", ConfigTableService.GetLocalizedStringsByLanguageForEditor("zh-Hans")["ui.title"]);
            Assert.IsNull(ConfigTableService.GetLocalizedStringsByLanguageForEditor("ja"), "没自报过的语言取不到列");
        }

        #endregion

        #region 关闭语义 [SHUTDOWN]

        [Test]
        public void OnShutdown_ClearsHandler_AndFacadeFallsBackToDegraded()
        {
            InstallDefaultHandler();

            // 回摆后后端即注册实体：容器销毁路径（OnShutdown 失效钩子）承担「关闭后摘引用」契约
            var handler = (DefaultConfigTableBackend)ConfigTableService.Internal_PeekHandler();
            ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();
            ((Moirai.Atropos.IServiceLifecycle)handler).Destroy();

            Assert.IsNull(ConfigTableService.Internal_PeekHandler(), "关闭后必须摘掉后端引用。");
            Assert.IsNull(ConfigTableService.GetUIWindowLocation("any"),
                "关闭后外观应回到降级值（null），而不是继续用已关闭的后端。");
        }

        [Test]
        public void OnShutdown_WithoutHandler_IsNoOp()
        {
            // 未初始化状态重复销毁幂等（状态机守卫）
            var handler = new DefaultConfigTableBackend();

            Assert.DoesNotThrow(() => ((Moirai.Atropos.IServiceLifecycle)handler).Destroy());
            Assert.IsNull(ConfigTableService.Internal_PeekHandler());
        }

        #endregion

        #region 服务契约 [SERVICE CONTRACT]

        [Test]
        public void Service_IsRegisteredViaBinding()
        {
            // 注册路径 = [ProviderHandlerHost] 契约绑定（WarmHandler 预热 + 懒链注册）
            var host = typeof(ConfigTableService).GetCustomAttribute<ProviderHandlerHostAttribute>();
            Assert.IsNotNull(host, "门面必须保留 [ProviderHandlerHost]（契约绑定即注册的声明源）");
            Assert.IsTrue(typeof(Moirai.Atropos.IService).IsAssignableFrom(typeof(DefaultConfigTableBackend)),
                "后端必须是 ServiceBase 注册实体");
        }

        [Test]
        public void Service_Priority_IsMidTier()
        {
            // 回摆后 Priority 随后端声明
            Assert.AreEqual(ServicePriorityOrder.MID_TIER, new DefaultConfigTableBackend().Priority);
        }

        /// <summary>
        /// 兜底后端不读任何资源：它不该替游戏侧后端预占初始化序位。
        /// </summary>
        /// <remarks>读表的真实后端（如 Luban 处理器）按需在首次访问时取数，届时资源服务必然已就绪。</remarks>
        [Test]
        public void DefaultBackend_DeclaresNoServiceDependency()
        {
            ServiceDependencyAttribute[] declared = typeof(DefaultConfigTableBackend)
                .GetCustomAttributes(typeof(ServiceDependencyAttribute), false)
                .Cast<ServiceDependencyAttribute>()
                .ToArray();

            Assert.IsEmpty(declared);
        }

        #endregion

        #region 辅助 [HELPERS]

        private static void InstallDefaultHandler()
        {
            ConfigTableService.Internal_UseHandler(new DefaultConfigTableBackend());
        }

        /// <summary>
        /// 经 <see cref="LogUtility.onMessageLogged"/> 捕获日志（Handler 无关的唯一稳定通道）。
        /// </summary>
        private sealed class LogCapture : IDisposable
        {
            private readonly List<(ELogLevel Level, string Message)> _entries = new List<(ELogLevel, string)>();

            public LogCapture()
            {
                LogUtility.onMessageLogged += OnLogged;
            }

            /// <summary>统计指定级别、正文含指定片段的日志条数。</summary>
            public int Count(ELogLevel level, string fragment)
            {
                var count = 0;
                for (var i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i].Level == level && _entries[i].Message != null
                        && _entries[i].Message.Contains(fragment, StringComparison.Ordinal))
                    {
                        count++;
                    }
                }

                return count;
            }

            public void Dispose()
            {
                LogUtility.onMessageLogged -= OnLogged;
            }

            private void OnLogged(ELogLevel level, string message, Exception exception)
            {
                _entries.Add((level, message));
            }
        }

        #endregion
    }
}
