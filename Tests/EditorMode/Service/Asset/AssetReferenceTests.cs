using System;
using Moirai.Atropos.Asset;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UObject = UnityEngine.Object;
using Moirai.Atropos;

namespace Service.Asset
{
    /// <summary>
    /// AssetReference 弱引用的序列化形状、编辑器回退加载、释放生命周期与 GUID 解析降级口径。
    /// </summary>
    /// <remarks>
    /// 服务未就绪（handler 置 null）时按编辑器直读路径解析：GUID → 对象走 <c>AssetDatabase</c>（不依赖工程内容），
    /// GUID → location 走收集器地址索引（须资源已被收集）。
    /// </remarks>
    public sealed class AssetReferenceTests
    {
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

        #region 序列化形状 [SERIALIZATION SHAPE]

        [Test]
        public void Serialization_RoundTrip_PreservesGuidAndPackageName()
        {
            ReferenceHost host = ScriptableObject.CreateInstance<ReferenceHost>();
            ReferenceHost restored = ScriptableObject.CreateInstance<ReferenceHost>();
            try
            {
                host.m_Reference.GUID = TestScriptGuid();
                host.m_Reference.PackageName = "TestPackage";
                host.m_ArrayRefs[0].GUID = TestScriptGuid();

                string json = EditorJsonUtility.ToJson(host);
                EditorJsonUtility.FromJsonOverwrite(json, restored);

                Assert.AreEqual(host.m_Reference.GUID, restored.m_Reference.GUID);
                Assert.AreEqual(host.m_Reference.PackageName, restored.m_Reference.PackageName);
                Assert.AreEqual(host.m_ArrayRefs[0].GUID, restored.m_ArrayRefs[0].GUID);
                Assert.IsFalse(restored.m_Reference.IsLoaded, "运行时缓存不得进序列化快照。");
            }
            finally
            {
                UObject.DestroyImmediate(host);
                UObject.DestroyImmediate(restored);
            }
        }

        #endregion

        #region 编辑器回退加载 [EDITOR FALLBACK LOADING]

        [Test]
        public void LoadAssetAsync_ServiceUnready_ResolvesViaAssetDatabase()
        {
            AssetReference<MonoScript> reference = new AssetReference<MonoScript> { GUID = TestScriptGuid() };

            MonoScript script = reference.LoadAssetAsync().GetAwaiter().GetResult();

            Assert.IsNotNull(script);
            Assert.IsTrue(reference.IsLoaded);
        }

        [Test]
        public void ReleaseAsset_AfterEditorLoad_ClearsCache()
        {
            AssetReference<MonoScript> reference = new AssetReference<MonoScript> { GUID = TestScriptGuid() };
            reference.LoadAssetAsync().GetAwaiter().GetResult();

            reference.ReleaseAsset();
            reference.ReleaseAsset(); // 重复释放必须安全

            Assert.IsFalse(reference.IsLoaded);
        }

        #endregion

        #region GUID 解析降级 [GUID RESOLUTION DEGRADE]

        [Test]
        public void TryGetLocationFromGuid_ServiceUnready_UncollectedGuid_ReturnsFalse()
        {
            // 编辑态 location 解析改由收集器地址索引负责；未纳入收集器的测试脚本 GUID 不再回退资产路径
            string guid = TestScriptGuid();

            bool resolved = GameApp.Asset.TryGetLocationFromGuid(guid, out string location);

            Assert.IsFalse(resolved);
            Assert.IsNull(location);
        }

        #endregion

        /// <summary>
        /// 本测试脚本自身的资源 GUID：任何装了本包的工程里都存在的稳定解析目标。
        /// </summary>
        private static string TestScriptGuid()
        {
            string[] guids = AssetDatabase.FindAssets("AssetReferenceTests t:Script");
            Assert.IsNotEmpty(guids, "找不到 AssetReferenceTests 脚本资源。");
            return guids[0];
        }

        /// <summary>
        /// 序列化宿主：单引用与数组引用两个槽位。
        /// </summary>
        private sealed class ReferenceHost : ScriptableObject
        {
            [SerializeField] internal AssetReference<MonoScript> m_Reference = new AssetReference<MonoScript>();
            [SerializeField] internal AssetReference<MonoScript>[] m_ArrayRefs = { new AssetReference<MonoScript>() };
        }
    }
}
