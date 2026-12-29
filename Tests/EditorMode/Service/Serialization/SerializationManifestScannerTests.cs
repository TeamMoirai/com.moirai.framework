using System.Linq;
using Moirai.Atropos.Editor;
using NUnit.Framework;

namespace Service.Serialization
{
    /// <summary>
    /// Scanner 采集测试：真实工程下 C# 声明采集必须覆盖已知后端，派生候选可配置纳入。
    /// </summary>
    public class SerializationManifestScannerTests
    {
        [Test]
        public void CollectDeclaredTypes_KnownHandler_IsIncluded()
        {
            var types = SerializationManifestScanner.CollectDeclaredTypes();

            Assert.IsTrue(types.Contains("Moirai.Atropos.Save.SaveServiceSettings"),
                "设置类型自身应作为 SerializeReference 字段的宿主被采集");
            Assert.IsTrue(types.Contains("Moirai.Atropos.Save.JsonSaveSerializer"),
                "内置 JSON 序列化器应作为已知派生候选被采集");
        }

        /// <summary>
        /// 原名：CollectDeclaredTypes_嵌套引用字段_后端内持有的后端一并采集
        /// </summary>
        [Test]
        public void CollectDeclaredTypes_NestedReferenceFields_CollectsBackendsHeldInsideBackends()
        {
            var types = SerializationManifestScanner.CollectDeclaredTypes();

            Assert.IsTrue(types.Contains("Moirai.Atropos.Save.FileSaveStorageBackend"),
                "SaveBackend.m_StorageBackend 持有的存储后端同样写进资产");
            Assert.IsTrue(types.Contains("Moirai.Atropos.Save.StaticKeyDerivationStrategy"),
                "AESEncryptedSaveBackend.m_KeyProvider 持有的密钥提供方同样写进资产");
            Assert.IsTrue(types.Contains("Moirai.Atropos.Save.GZipCompressionStrategy"),
                "SaveBackend.m_CompressionProvider 持有的压缩提供方同样写进资产");
            Assert.IsTrue(types.Contains("Moirai.Atropos.Save.RestCloudSaveKvStore"),
                "CloudSaveStorageBackend.m_RemoteStore 持有的远端存储同样写进资产");
        }

        /// <summary>
        /// 原名：CollectRequiredAssemblies_仅编辑器程序集_不进AOT覆盖要求
        /// </summary>
        [Test]
        public void CollectRequiredAssemblies_EditorOnlyAssemblies_ExcludedFromAotCoverage()
        {
            var assemblies = SerializationManifestScanner.CollectRequiredAssemblies();

            Assert.IsFalse(assemblies.Any(a => a.EndsWith(".Editor", System.StringComparison.Ordinal)),
                "只在编辑器编译的程序集不进包，不该被要求 link.xml 覆盖");
            CollectionAssert.Contains(assemblies, "Moirai.Atropos", "进包的候选类型所在程序集仍须覆盖");
        }

        [Test]
        public void CollectSaveBackends_IncludesBuiltInJsonSerializer()
        {
            var backends = SerializationManifestScanner.CollectSaveBackends();

            var json = backends.FirstOrDefault(b => b.TypeName == "Moirai.Atropos.Save.JsonSaveSerializer");
            Assert.IsNotNull(json, "内置 JSON 后端应经 [RegisterSerializer] 被采集");
            Assert.AreEqual((int)Moirai.Atropos.Save.SaveBackendIds.JSON, json.BackendId, "内置后端 ID 应实例化读出");
            Assert.IsFalse(backends.Any(b => b.TypeName.StartsWith("Service.", System.StringComparison.Ordinal)),
                "测试程序集的 [RegisterSerializer] 桩不得进入清单");
        }

    }
}
