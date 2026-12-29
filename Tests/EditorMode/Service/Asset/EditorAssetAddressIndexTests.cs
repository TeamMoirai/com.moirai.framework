using System.Collections.Generic;
using Moirai.Atropos.Asset;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UObject = UnityEngine.Object;
using Moirai.Atropos;

namespace Service.Asset
{
    /// <summary>
    /// 编辑器地址索引（YooAsset 收集器 → location/GUID 分表）与 <see cref="GameApp.Asset.TryGetLocationFromGuid"/> 的编辑态语义。
    /// </summary>
    public sealed class EditorAssetAddressIndexTests
    {
        private IAssetService _savedHandler;

        [SetUp]
        public void SetUp()
        {
            _savedHandler = AssetService.Internal_PeekHandler();
            AssetService.Internal_UseHandler(null);
            EditorAssetAddressIndex.Internal_ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            EditorAssetAddressIndex.Internal_ResetForTests();
            AssetService.Internal_UseHandler(_savedHandler);
        }

        [Test]
        public void Override_SameLocationAcrossPackages_MapsPerPackage()
        {
            EditorAssetAddressIndex.Internal_OverrideForTests("PkgA",
                new Dictionary<string, string> { { "icon/shared", "guid-a" } });
            EditorAssetAddressIndex.Internal_OverrideForTests("PkgB",
                new Dictionary<string, string> { { "icon/shared", "guid-b" } });

            Assert.IsTrue(GameApp.Asset.TryGetLocationFromGuid("guid-a", out string locationA, "PkgA"));
            Assert.AreEqual("icon/shared", locationA);
            Assert.IsTrue(GameApp.Asset.TryGetLocationFromGuid("guid-b", out string locationB, "PkgB"));
            Assert.AreEqual("icon/shared", locationB);
            Assert.IsFalse(GameApp.Asset.TryGetLocationFromGuid("guid-a", out _, "PkgB"));
            Assert.IsFalse(GameApp.Asset.TryGetLocationFromGuid("guid-b", out _, "PkgA"));
        }

        [Test]
        public void Invalidate_ClearsCachedTables_AndNextLookupFails()
        {
            EditorAssetAddressIndex.Internal_OverrideForTests("PkgA",
                new Dictionary<string, string> { { "icon/a", "guid-a" } });
            Assert.AreEqual(1, EditorAssetAddressIndex.Internal_CachedPackageCount);
            Assert.IsTrue(GameApp.Asset.TryGetLocationFromGuid("guid-a", out _, "PkgA"));

            EditorAssetAddressIndex.Invalidate();

            Assert.AreEqual(0, EditorAssetAddressIndex.Internal_CachedPackageCount);
            Assert.IsFalse(GameApp.Asset.TryGetLocationFromGuid("guid-a", out _, "PkgA"));
        }

        [Test]
        public void RealCollector_ResolvesCollectedAsset_AndLocationLoadsSameObject()
        {
            string assetPath = FindCollectedAssetPath();
            if (assetPath == null)
            {
                Assert.Ignore("工程里找不到已收录的资产，真实收集器索引用例无从验证。");
                return;
            }

            string guid = AssetDatabase.AssetPathToGUID(assetPath);
            Assert.IsTrue(GameApp.Asset.TryGetLocationFromGuid(guid, out string location),
                "编辑态 TryGetLocationFromGuid 应经收集器地址索引解析已收录资产");
            Assert.IsFalse(string.IsNullOrEmpty(location));

            UObject expected = AssetDatabase.LoadAssetAtPath<UObject>(assetPath);
            Assert.IsNotNull(expected);
            Assert.IsTrue(GameApp.Asset.TryLoadAsset(location, out UObject loaded),
                "按索引给出的 location 应能直读到同一资源");
            Assert.AreSame(expected, loaded);
            Assert.GreaterOrEqual(EditorAssetAddressIndex.Internal_CachedPackageCount, 1);
        }

        [Test]
        public void UncollectedGuid_ReturnsFalse()
        {
            string[] guids = AssetDatabase.FindAssets("EditorAssetAddressIndexTests t:Script");
            Assert.IsNotEmpty(guids);

            // 测试脚本位于 Packages/ 下，不在工程收集器路径中：编辑态不再回退资产路径
            Assert.IsFalse(GameApp.Asset.TryGetLocationFromGuid(guids[0], out string location));
            Assert.IsNull(location);
        }

        /// <summary>
        /// 从工程收集目录里取一个具体资产路径（优先配置资源目录，避免挑到未收集的散件）。
        /// </summary>
        private static string FindCollectedAssetPath()
        {
            string[] folders = { "Assets/AssetRaw/Default/Config", "Assets/AssetRaw/Default", "Assets/AssetRaw" };
            foreach (string folder in folders)
            {
                if (!AssetDatabase.IsValidFolder(folder)) continue;

                string[] guids = AssetDatabase.FindAssets("", new[] { folder });
                foreach (string guid in guids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!string.IsNullOrEmpty(path) && !AssetDatabase.IsValidFolder(path))
                    {
                        return path;
                    }
                }
            }

            return null;
        }
    }
}
