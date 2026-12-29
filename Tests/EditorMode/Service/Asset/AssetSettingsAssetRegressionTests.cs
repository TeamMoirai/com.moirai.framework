using Moirai.Atropos.Asset;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Service.Asset
{
    /// <summary>
    /// 真实设置资产的回归门禁：读的是工程里那份 <c>AssetServiceSettings.asset</c>，不是测试自造的实例。
    /// </summary>
    /// <remarks>
    /// <c>[SerializeReference]</c> 的后端引用一旦静默失效（改名、挪程序集、类型下线），Unity 不报错，
    /// 只把那条引用读成 null——服务照样初始化成功，之后每一次取用都打在空后端上，这是它唯一的自动防线。 <br />
    /// 值比对走 <see cref="SerializedObject"/> 的原生字段对公开属性：属性层加过夹取、换过默认值或忘了转发，
    /// 都会在这里露出来。
    /// </remarks>
    public sealed class AssetSettingsAssetRegressionTests
    {
        [Test]
        public void SettingsAsset_HandlerReferenceResolvesToConcreteBackend()
        {
            if (LoadProjectSettings() == null)
            {
                return;
            }

            IAssetService handler = AssetServiceSettings.AssetBackend;
            Assert.IsNotNull(handler,
                "后端引用读成了 null——[SerializeReference] 记录的类型名在当前程序集里已经找不到，" +
                "而 Unity 不会为这件事报任何错");
            Assert.IsInstanceOf<YooAssetBackend>(handler,
                "入库资产配的是 YooAsset 后端；换后端要连这份断言一起改，不要让它替改动放行");
            Assert.False(string.IsNullOrEmpty(handler.DefaultPackageName),
                "默认包名为空：取用会全部落到一个不存在的包上");

            // 未配置的可选引用必须读回 null，而不是"非 null 的零值对象"——后者会让所有判空守卫失效。
            Assert.IsNull(((YooAssetBackend)handler).EncryptorHandler);
        }

        /// <summary>
        /// 取工程里那份设置资产；没有就整组忽略（包不能要求宿主工程一定有这份资产）。
        /// </summary>
        /// <remarks>
        /// 多于一份时直接判失败而不是忽略：加载方按类型名搜资产，此时"打包后取到哪一份"已经不确定。
        /// </remarks>
        private static AssetServiceSettings LoadProjectSettings()
        {
            string[] guids = AssetDatabase.FindAssets("t:AssetServiceSettings");
            if (guids.Length == 0)
            {
                Assert.Ignore("本工程没有 AssetServiceSettings.asset，整套配置真值门禁无从校验。");
                return null;
            }

            Assert.AreEqual(1, guids.Length, "AssetServiceSettings 资产有多份，Resources.Load 取到哪一份不确定。");
            return AssetDatabase.LoadAssetAtPath<AssetServiceSettings>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }
    }
}
