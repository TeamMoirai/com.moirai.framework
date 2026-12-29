using Moirai.Atropos.Asset;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Moirai.Atropos;

namespace Service.Asset
{
    /// <summary>
    /// 编辑器预览取资产的门禁：<see cref="GameApp.Asset.TryLoadAsset{T}"/> 在服务未初始化时的编辑态分支。
    /// </summary>
    /// <remarks>
    /// 判据是「同一份地址、同一个对象」——必须与 <c>AssetDatabase.LoadAssetAtPath</c> 给出同一实例，
    /// 否则 Inspector 里看到的"对"就不是运行期那份。 <br />
    /// 编辑态分支不取租约、不进记录表（Inspector 每次重绘都会调用，每次重绘租一份就是纯泄漏）；
    /// 同一次调用在运行期已初始化时改走租约路径，所以预览侧的调用点都先判非播放态。
    /// </remarks>
    public sealed class EditorPreviewAssetTests
    {
        [SetUp]
        public void SetUp()
        {
            // 预览取数（PreviewHandler 槽优先回退 settings）的前提是干净槽
            AssetService.Internal_UseHandler(null);
        }

        [Test]
        public void UnknownLocation_ReturnsNullInsteadOfThrowing()
        {
            // 预览在 Inspector 的重绘路径上，取不到只能是 false——抛出去会让组件面板打不开
            Assert.IsFalse(GameApp.Asset.TryLoadAsset<Object>(
                "Assets/__MoiraiPreviewProbe__/Absent.png", out var missingAsset));
            Assert.IsNull(missingAsset);
        }

        [Test]
        public void KnownAssetPath_ReturnsTheSameObjectAsAssetDatabase()
        {
            string path = FindAnyImportedAssetPath();
            if (path == null)
            {
                Assert.Ignore("工程里找不到可直读的贴图资产，正向取数用例无从验证。");
                return;
            }

            var expected = AssetDatabase.LoadAssetAtPath<Object>(path);
            Assert.IsNotNull(expected, $"资产库本身取不到 {path}，是夹具挑错了路径");

            Assert.IsTrue(GameApp.Asset.TryLoadAsset<Object>(path, out var actual));
            Assert.AreSame(expected, actual, "取用族的编辑态分支与 AssetDatabase 直读不是同一个对象：地址到资产的换算分叉了");
        }

        [Test]
        public void TryLoadAssetByGuid_KnownGuid_ReturnsSameObjectAsAssetDatabase()
        {
            string path = FindAnyImportedAssetPath();
            if (path == null)
            {
                Assert.Ignore("工程里找不到可直读的贴图资产，GUID 直读用例无从验证。");
                return;
            }

            string guid = AssetDatabase.AssetPathToGUID(path);
            var expected = AssetDatabase.LoadAssetAtPath<Object>(path);
            Assert.IsNotNull(expected, $"资产库本身取不到 {path}，是夹具挑错了路径");

            Assert.IsTrue(GameApp.Asset.TryLoadAssetByGuid(guid, out Object actual));
            Assert.AreSame(expected, actual);
            Assert.IsTrue(GameApp.Asset.TryLoadAssetByGuid(guid, typeof(Object), out Object typed));
            Assert.AreSame(expected, typed);
            Assert.IsTrue(GameApp.Asset.TryGetAssetPathFromGuid(guid, out string resolvedPath));
            Assert.AreEqual(path, resolvedPath);
        }

        [Test]
        public void TryLoadAssetByGuid_AbsentGuid_ReturnsFalse()
        {
            Assert.IsFalse(GameApp.Asset.TryLoadAssetByGuid<Object>(
                "ffffffffffffffffffffffffffffffff", out Object missing));
            Assert.IsNull(missing);
            Assert.IsFalse(GameApp.Asset.TryGetAssetPathFromGuid(
                "ffffffffffffffffffffffffffffffff", out string path));
            Assert.IsNull(path);
        }

        [Test]
        public void TryLoadAssetByName_SubAsset_ReturnsSameObjectAsAssetDatabase()
        {
            string path = FindAnySpriteSubAssetPath(out Sprite expected);
            if (path == null)
            {
                Assert.Ignore("工程里找不到带子精灵的贴图资产，按名子资产用例无从验证。");
                return;
            }

            string guid = AssetDatabase.AssetPathToGUID(path);

            Assert.IsTrue(GameApp.Asset.TryLoadAssetByName(path, expected.name, out Sprite byLocation));
            Assert.AreSame(expected, byLocation);
            Assert.IsTrue(GameApp.Asset.TryLoadAssetByGuid<Sprite>(guid, expected.name, out Sprite byGuid));
            Assert.AreSame(expected, byGuid);
            Assert.AreSame(expected, SpriteReference.LoadEditorSubSprite(guid, expected.name));

            Sprite byAsync = GameApp.Asset.TryLoadAssetByNameAsync<Sprite>(path, expected.name).GetAwaiter().GetResult();
            Assert.AreSame(expected, byAsync);
        }

        [Test]
        public void TryLoadAssetAsync_KnownAssetPath_ReturnsSameObjectAsAssetDatabase()
        {
            string path = FindAnyImportedAssetPath();
            if (path == null)
            {
                Assert.Ignore("工程里找不到可直读的贴图资产，异步直读用例无从验证。");
                return;
            }

            var expected = AssetDatabase.LoadAssetAtPath<Object>(path);
            Assert.IsNotNull(expected);

            Object actual = GameApp.Asset.TryLoadAssetAsync<Object>(path).GetAwaiter().GetResult();
            Assert.AreSame(expected, actual);
        }

        /// <summary>
        /// 取一份工程里必然导入过的贴图路径（没有则返回 null，由用例自行 Ignore）。
        /// </summary>
        private static string FindAnyImportedAssetPath()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D");
            return guids.Length == 0 ? null : AssetDatabase.GUIDToAssetPath(guids[0]);
        }

        /// <summary>
        /// 取一份带子精灵的贴图路径与第一个子精灵（没有则返回 null，由用例自行 Ignore）。
        /// </summary>
        private static string FindAnySpriteSubAssetPath(out Sprite sprite)
        {
            sprite = null;
            string[] guids = AssetDatabase.FindAssets("t:Sprite");
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path)) continue;

                Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
                foreach (Object asset in assets)
                {
                    if (asset is Sprite candidate)
                    {
                        sprite = candidate;
                        return path;
                    }
                }
            }

            return null;
        }
    }
}
