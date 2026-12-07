using System;
using System.Collections.Generic;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using NUnit.Framework;

namespace Service.Asset
{
    /// <summary>
    /// <see cref="AssetService"/> 未就绪时的降级行为：配置写入必须抛错，读数必须回空不回 null。
    /// </summary>
    /// <remarks>
    /// 两格都经 <see cref="AssetService.Internal_PeekHandler"/>/<see cref="AssetService.Internal_UseHandler"/> <br />
    /// 把门面处理器换成 null 再调公共入口，出门还原。<br />
    /// 写侧抛 <see cref="GameException"/> 防「静默丢写」；读侧回空数组防调用方 <c>foreach</c> NRE。
    /// </remarks>
    public sealed class AssetFacadeUnreadyDegradationTests
    {
        /// <summary>
        /// 配置属性 setter 走 <c>RequireHandler()</c>：未就绪时抛 <see cref="GameException"/>，不得静默丢写。
        /// </summary>
        [Test]
        public void ConfigSetters_WhenHandlerUnready_ThrowInsteadOfSilentDrop()
        {
            IAssetService saved = AssetService.Internal_PeekHandler();
            AssetService.Internal_UseHandler(null);
            try
            {
                Assert.Throws<GameException>(() => { AssetService.HostServerURL = "https://example.invalid"; });
                Assert.Throws<GameException>(() => { AssetService.DefaultPackageName = "Pkg"; });
                Assert.Throws<GameException>(() => { AssetService.IdleAssetCapacity = 8; });
            }
            finally
            {
                AssetService.Internal_UseHandler(saved);
            }
        }

        /// <summary>
        /// 服务未就绪时 <c>GetAssetInfos(tag/tags)</c> 必须回空数组而不是 null，调用方 <c>foreach</c> 不得 NRE。
        /// </summary>
        /// <remarks>
        /// 读降级口径与 <c>HasAsset</c> 给 NotExist、<c>IsLocationValid</c> 给 false 对齐。
        /// </remarks>
        [Test]
        public void GetAssetInfos_WhenHandlerUnready_ReturnsEmptyNotNull()
        {
            IAssetService saved = AssetService.Internal_PeekHandler();
            AssetService.Internal_UseHandler(null);
            try
            {
                AssetInfoEntry[] byTag = AssetService.GetAssetInfos("Preload");
                Assert.IsNotNull(byTag, "GetAssetInfos(tag) 未就绪时不得返回 null。");
                Assert.IsEmpty(byTag);

                AssetInfoEntry[] byTags = AssetService.GetAssetInfos(new[] { "Preload" });
                Assert.IsNotNull(byTags, "GetAssetInfos(tags) 未就绪时不得返回 null。");
                Assert.IsEmpty(byTags);
            }
            finally
            {
                AssetService.Internal_UseHandler(saved);
            }
        }

        /// <summary>
        /// 未就绪读的降级契约：同一门面在 null 窗口内连续多次读，全部静默降级且不产生任何告警。
        /// </summary>
        /// <remarks>
        /// 服务门面读面走 AppServiceCache，不再有「未就绪读一次性告警闩」——降级为静默语义； <br />
        /// 本用例转为守这个新契约：降级值照常返回、日志面零告警。
        /// </remarks>
        [Test]
        public void UnreadyRead_DegradesSilently_WithoutWarnings()
        {
            IAssetService saved = AssetService.Internal_PeekHandler();
            AssetService.Internal_UseHandler(null);

            var warnings = new List<string>();
            void OnMessage(LogHandler.ELogLevel level, string message, Exception _)
            {
                if (level == LogHandler.ELogLevel.Warning) warnings.Add(message);
            }

            LogUtility.onMessageLogged += OnMessage;
            try
            {
                _ = AssetService.GetAssetInfos("Preload");
                _ = AssetService.GetAssetInfos("Preload");
                _ = AssetService.GetAssetInfos("Preload");
            }
            finally
            {
                LogUtility.onMessageLogged -= OnMessage;
                AssetService.Internal_UseHandler(saved);
            }

            Assert.IsEmpty(warnings,
                "未就绪读不再产生告警（缓存读面静默降级），不得随读次数放大");
        }
    }
}
