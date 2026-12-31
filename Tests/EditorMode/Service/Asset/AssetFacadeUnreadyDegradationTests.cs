using System;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using NUnit.Framework;
using UnityEditor;

namespace Service.Asset
{
    /// <summary>
    /// 服务未就绪时的访问契约：编辑态 <see cref="GameApp.Asset"/> 返回只读直读兜底实例，
    /// 取用族自动分流到 <c>AssetDatabase</c>，非预览成员仍 fail-fast；
    /// <see cref="GameApp.Get{T}"/> / <see cref="GameApp.TryGet{T}"/> 只读已绑定实例，不触发懒装配。
    /// </summary>
    public sealed class AssetFacadeUnreadyDegradationTests
    {
        private const string FRAMEWORK_SCRIPT_PATH = "Packages/com.moirai.framework/Runtime/Services/Asset/AssetService.cs";

        [SetUp]
        public void SetUp() => AssetService.Internal_UseBackend(null);

        [TearDown]
        public void TearDown() => AssetService.Internal_UseBackend(null);

        /// <summary>
        /// 未绑定服务时容器读面保持未绑定；编辑态资源入口直读成功，但非预览成员不得静默返回半装配实例。
        /// </summary>
        [Test]
        public void Accessor_WhenHandlerUnready_EditorDirectReadFallbackOnly()
        {
            Assert.IsFalse(GameApp.IsAvailable<IAssetService>());
            Assert.IsFalse(GameApp.TryGet<IAssetService>(out IAssetService service));
            Assert.IsNull(service);
            Assert.Throws<InvalidOperationException>(() => { _ = GameApp.Get<IAssetService>(); });

            IAssetService fallback = GameApp.Asset;
            Assert.IsNotNull(fallback);
            Assert.IsFalse(fallback.IsInitialized);
            Assert.IsTrue(GameApp.Asset.TryLoadAsset<MonoScript>(FRAMEWORK_SCRIPT_PATH, out MonoScript script));
            Assert.IsNotNull(script);
            Assert.Throws<InvalidOperationException>(() => { GameApp.Asset.HostServerURL = "https://example.invalid"; });
        }
    }
}
