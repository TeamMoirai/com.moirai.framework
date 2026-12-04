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
    }
}
