using Moirai.Atropos.Asset;
using NUnit.Framework;
using UnityEngine;
using UObject = UnityEngine.Object;
using Moirai.Atropos;

namespace Service.Asset
{
    /// <summary>
    /// 播放态资源入口三态判定：Play 中禁用编辑器直读，服务未初始化时与真机一致返回失败。
    /// </summary>
    /// <remarks>
    /// 编辑态直读只在编辑器非播放态生效（<c>#if UNITY_EDITOR</c> + 非播放判定）；Play 中同一条资源路径必须走运行时后端，
    /// 未就绪则返回 <c>false</c>/<c>null</c>，不能从 <c>AssetDatabase</c> 偷读。 <br />
    /// 这里的路径在编辑器里确实存在且可直读，因此若直读分支未被播放态判定拦住，断言会稳定失败。
    /// </remarks>
    public sealed class EditorDirectReadPlayModeTests
    {
        private const string FRAMEWORK_SCRIPT_PATH = "Packages/com.moirai.framework/Runtime/Services/Asset/GameApp.Asset.cs";

        private IAssetService _savedHandler;

        [SetUp]
        public void SetUp()
        {
            _savedHandler = AssetService.Internal_PeekHandler();
            AssetService.Internal_UseHandler(null);
        }

        [TearDown]
        public void TearDown()
        {
            AssetService.Internal_UseHandler(_savedHandler);
        }

        [Test]
        public void PlayMode_Uninitialized_DirectReadEntriesReturnFailure()
        {
#if UNITY_EDITOR
            Assert.IsFalse(AssetService.IsEditorDirectReadAvailable,
                "Play 中编辑态直读判定必须为 false");
#endif
            Assert.IsTrue(Application.isPlaying);

            // Play 中服务未绑定：GameApp 访问器 fail-fast，容错探测走 TryGet
            Assert.IsFalse(GameApp.IsAvailable<IAssetService>());
            Assert.Throws<System.InvalidOperationException>(() => { _ = GameApp.Asset; });

            // 未就绪时内部预览入口与真机一致返回失败，不得从 AssetDatabase 偷读
            Assert.IsFalse(AssetService.TryLoadAsset<UObject>(FRAMEWORK_SCRIPT_PATH, out UObject loaded));
            Assert.IsNull(loaded);
            Assert.IsNull(AssetService.TryLoadAssetAsync<UObject>(FRAMEWORK_SCRIPT_PATH).GetAwaiter().GetResult());

            // GUID 直读/地址索引同样是编辑态专属，Play 中未初始化不得偷读资产库
            Assert.IsFalse(AssetService.TryLoadAssetByGuid<UObject>("ffffffffffffffffffffffffffffffff", out _));
            Assert.IsFalse(AssetService.TryGetLocationFromGuid("ffffffffffffffffffffffffffffffff", out _));
            Assert.IsFalse(AssetService.TryGetAssetPathFromGuid("ffffffffffffffffffffffffffffffff", out _));
        }
    }
}
