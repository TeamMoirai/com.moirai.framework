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

        [Test]
        public void CollectDeclaredTypes_ResultIsSortedAndUnique()
        {
            var types = SerializationManifestScanner.CollectDeclaredTypes().ToList();

            CollectionAssert.AreEqual(types, types.Distinct().OrderBy(t => t, System.StringComparer.Ordinal));
        }

        [Test]
        public void CollectDeclaredTypes_嵌套引用字段_后端内持有的后端一并采集()
        {
            var types = SerializationManifestScanner.CollectDeclaredTypes();

            Assert.IsTrue(types.Contains("Moirai.Atropos.Save.FileSaveStorageBackend"),
                "SaveServiceHandler.m_StorageBackend 持有的存储后端同样写进资产");
            Assert.IsTrue(types.Contains("Moirai.Atropos.Save.StaticSaveKeyProvider"),
                "AESEncryptedSaveHandler.m_KeyProvider 持有的密钥提供方同样写进资产");
            Assert.IsTrue(types.Contains("Moirai.Atropos.Save.GZipCompressionProvider"),
                "SaveServiceHandler.m_CompressionProvider 持有的压缩提供方同样写进资产");
            Assert.IsTrue(types.Contains("Moirai.Atropos.Save.RestCloudSaveKvStore"),
                "CloudSaveStorageBackend.m_RemoteStore 持有的远端存储同样写进资产");
        }

        [Test]
        public void CollectAssemblies_IncludesFrameworkAndExcludesTests()
        {
            var assemblies = SerializationManifestScanner.CollectRequiredAssemblies();

            CollectionAssert.Contains(assemblies, "Moirai.Atropos",
                "生产类型所在程序集应被采集");
            Assert.IsFalse(assemblies.Any(a => a.IndexOf("Tests", System.StringComparison.Ordinal) >= 0),
                "测试程序集不应进入 AOT 覆盖要求");
        }

        [Test]
        public void CollectRequiredAssemblies_仅编辑器程序集_不进AOT覆盖要求()
        {
            var assemblies = SerializationManifestScanner.CollectRequiredAssemblies();

            Assert.IsFalse(assemblies.Any(a => a.EndsWith(".Editor", System.StringComparison.Ordinal)),
                "只在编辑器编译的程序集不进包，不该被要求 link.xml 覆盖");
            CollectionAssert.Contains(assemblies, "Moirai.Atropos", "进包的候选类型所在程序集仍须覆盖");
        }

        [Test]
        public void CollectDeclaredTypes_ExcludesTestAssemblyTypes()
        {
            var types = SerializationManifestScanner.CollectDeclaredTypes();

            Assert.IsFalse(types.Any(t => t.StartsWith("Service.", System.StringComparison.Ordinal) ||
                                          t.StartsWith("Tests.", System.StringComparison.Ordinal)),
                "测试程序集中的桩类型不得进入生产基线（AOT 无需保留，改名也不该被守卫）");
        }
    }
}
