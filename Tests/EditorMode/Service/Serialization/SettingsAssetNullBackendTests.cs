using System.Collections.Generic;
using Moirai.Atropos.Editor;
using NUnit.Framework;

namespace Service.Serialization
{
    /// <summary>
    /// 设置资产后端完整性守卫：任一后端引用为 null 时报告资产路径与字段路径。
    /// </summary>
    public class SettingsAssetNullBackendTests
    {
        [Test]
        public void Validate_OptionalNullBackends_Pass()
        {
            var backends = new[]
            {
                new NullBackendFinding("Assets/A.asset", "m_Handler", false),
                new NullBackendFinding("Assets/B.asset", "m_Serializer", false)
            };

            IReadOnlyList<NullBackendFinding> invalid =
                SerializationBaselineGuard.FindNullBackends(backends);

            Assert.IsEmpty(invalid);
        }

        [Test]
        public void Validate_NullBackend_ReportsAssetAndField()
        {
            var backends = new[]
            {
                new NullBackendFinding("Assets/SaveServiceSettings.asset", "m_DefaultSerializer", true)
            };

            IReadOnlyList<NullBackendFinding> invalid =
                SerializationBaselineGuard.FindNullBackends(backends);

            Assert.AreEqual(1, invalid.Count);
            Assert.AreEqual("Assets/SaveServiceSettings.asset", invalid[0].AssetPath);
            Assert.AreEqual("m_DefaultSerializer", invalid[0].FieldPath);
        }

        [Test]
        public void Validate_OptionalNullBackend_Passes()
        {
            var backends = new[]
            {
                new NullBackendFinding("Assets/AssetServiceSettings.asset", "m_EncryptorHandler", false)
            };

            Assert.IsEmpty(SerializationBaselineGuard.FindNullBackends(backends),
                "可空的可选后端不应判为缺陷");
        }
    }
}
