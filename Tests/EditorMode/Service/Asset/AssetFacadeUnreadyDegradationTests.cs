using System;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using NUnit.Framework;

namespace Service.Asset
{
    /// <summary>
    /// 服务未就绪时的访问契约：<see cref="GameApp.Asset"/> 只读已绑定实例，未就绪即抛 <see cref="InvalidOperationException"/>，
    /// 不做懒装配与逐方法降级；容错读取走 <see cref="GameApp.TryGet{T}"/> / <see cref="GameApp.IsAvailable{T}"/>。
    /// </summary>
    public sealed class AssetFacadeUnreadyDegradationTests
    {
        [SetUp]
        public void SetUp() => AssetService.Internal_UseHandler(null);

        [TearDown]
        public void TearDown() => AssetService.Internal_UseHandler(null);

        /// <summary>
        /// 未绑定访问器直接抛 <see cref="InvalidOperationException"/>，不得静默返回半装配实例。
        /// </summary>
        [Test]
        public void Accessor_WhenHandlerUnready_ThrowsInvalidOperation()
        {
            Assert.IsFalse(GameApp.IsAvailable<IAssetService>());
            Assert.IsFalse(GameApp.TryGet<IAssetService>(out IAssetService service));
            Assert.IsNull(service);
            Assert.Throws<InvalidOperationException>(() => { _ = GameApp.Asset; });
            Assert.Throws<InvalidOperationException>(() => { GameApp.Asset.HostServerURL = "https://example.invalid"; });
        }
    }
}
