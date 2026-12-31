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
            _savedHandler = ConfigTableService.Internal_PeekBackend();
            ConfigTableService.Internal_UseBackend(null);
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
                ConfigTableService.Internal_UseBackend(_savedHandler);
            }
        }

        #region 无后端时的降级值 [DEGRADED VALUES]

        [Test]
        public void NoHandler_AccessorThrowsInvalidOperation()
        {
            Assert.IsFalse(GameApp.IsAvailable<IConfigTableService>());
            Assert.Throws<InvalidOperationException>(() => GameApp.ConfigTable.GetUIWindowLocation("any"));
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

        #endregion

        #region 能力协商 [CAPABILITY NEGOTIATION]

        /// <summary>
        /// 能力缺失只提示一次（每种能力一条），带能力的后端接管后闸门复位。
        /// </summary>
        /// <remarks>逐调用刷屏会让未转表的工程每开一个窗口、每加载一个图标都报一条，把真正有用的日志淹掉。</remarks>
        [Test]
        public void MissingCapability_HintsOncePerCapability_AndResetsWhenACapableBackendTakesOver()
        {
            // 先让带能力的后端走一趟成功路径：闸门复位，断言不依赖前序用例留下的闸门状态
            ConfigTableService.Internal_UseBackend(ConfigTableCapabilityStub.CreateBilingual());
            _ = GameApp.ConfigTable.LoadSpriteByID("icon.sword").GetAwaiter().GetResult();
            Assert.IsNotNull(GameApp.ConfigTable.GetUIWindowLocation("MainWindow"));

            InstallDefaultHandler();
            using (LogCapture capture = new LogCapture())
            {
                for (var i = 0; i < 2; i++)
                {
                    Assert.IsNull(GameApp.ConfigTable.LoadSpriteByID("icon.sword").GetAwaiter().GetResult());
                    Assert.IsNull(GameApp.ConfigTable.GetUIWindowLocation("MainWindow"));
                }

                Assert.AreEqual(2, capture.Count(ELogLevel.Warning, "provides no"),
                    "图标与窗口地址各提示一次，重复调用不再刷");
            }
        }

        #endregion

        #region 关闭语义 [SHUTDOWN]

        [Test]
        public void OnShutdown_ClearsHandler_AndFacadeFallsBackToDegraded()
        {
            InstallDefaultHandler();

            // 回摆后后端即注册实体：容器销毁路径（OnShutdown 失效钩子）承担「关闭后摘引用」契约
            var handler = (DefaultConfigTableBackend)ConfigTableService.Internal_PeekBackend();
            ((Moirai.Atropos.IServiceLifecycle)handler).Initialize();
            ((Moirai.Atropos.IServiceLifecycle)handler).Destroy();

            Assert.IsNull(ConfigTableService.Internal_PeekBackend(), "关闭后必须摘掉后端引用。");
            Assert.IsFalse(GameApp.IsAvailable<IConfigTableService>(), "关闭后外观应失效，不得继续投影已关闭的后端。");
            Assert.Throws<InvalidOperationException>(() => GameApp.ConfigTable.GetUIWindowLocation("any"));
        }

        #endregion

        #region 服务契约 [SERVICE CONTRACT]

        [Test]
        public void Service_IsRegisteredViaBinding()
        {
            // 注册路径 = [ProviderHandlerHost] 契约绑定（WarmBackend 预热 + 懒链注册）
            var host = typeof(ConfigTableService).GetCustomAttribute<ProviderHandlerHostAttribute>();
            Assert.IsNotNull(host, "门面必须保留 [ProviderHandlerHost]（契约绑定即注册的声明源）");
            Assert.IsTrue(typeof(Moirai.Atropos.IService).IsAssignableFrom(typeof(DefaultConfigTableBackend)),
                "后端必须是 ServiceBase 注册实体");
        }

        #endregion

        #region 辅助 [HELPERS]

        private static void InstallDefaultHandler()
        {
            ConfigTableService.Internal_UseBackend(new DefaultConfigTableBackend());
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
