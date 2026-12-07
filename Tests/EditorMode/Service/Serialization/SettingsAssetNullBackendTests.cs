using System;
using System.Collections.Generic;
using System.Linq;
using Moirai.Atropos.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Service.Serialization
{
    /// <summary>
    /// 设置资产后端完整性守卫：必填的后端引用为 null 时报告资产路径与字段路径，可选件不计。
    /// </summary>
    public class SettingsAssetNullBackendTests
    {
        [Serializable]
        private abstract class ProbeBackend
        {
        }

        [Serializable]
        private sealed class LeafProbe : ProbeBackend
        {
        }

        /// <summary>
        /// 充当设置资产的根：根上的引用字段一律必填，初值为 null 也一样。
        /// </summary>
        private sealed class RootProbe
        {
            [SerializeReference] internal ProbeBackend m_Required = new Holder();

            [SerializeReference] internal ProbeBackend m_Optional;
        }

        /// <summary>
        /// 带引用字段的探针后端：m_Required 初值非 null，m_Optional 初值即 null。
        /// </summary>
        [Serializable]
        private sealed class Holder : ProbeBackend
        {
            [SerializeReference] internal ProbeBackend m_Required = new LeafProbe();

            [SerializeReference] internal ProbeBackend m_Optional;

            [SerializeReference] internal ProbeBackend[] m_Items = { new LeafProbe() };
        }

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

        [Test]
        public void CollectNullBackends_设置上的引用字段为null_一律报出字段路径()
        {
            var root = new RootProbe { m_Required = null, m_Optional = null };
            var findings = new List<NullBackendFinding>();

            SerializationSettingsAssetScanner.CollectNullBackends(root, "Assets/Root.asset", _ => new Holder(), findings);

            CollectionAssert.AreEquivalent(new[] { "m_Required", "m_Optional" }, findings.Select(finding => finding.FieldPath));
            Assert.IsTrue(findings.All(finding => finding.AssetPath == "Assets/Root.asset" && finding.IsRequired));
        }

        [Test]
        public void CollectNullBackends_后端内初值非null的引用为null_按嵌套路径报出()
        {
            var root = new RootProbe { m_Required = new Holder { m_Required = null }, m_Optional = new LeafProbe() };
            var findings = new List<NullBackendFinding>();

            SerializationSettingsAssetScanner.CollectNullBackends(root, "Assets/Root.asset", _ => new Holder(), findings);

            Assert.AreEqual(1, findings.Count);
            Assert.AreEqual("m_Required.m_Required", findings[0].FieldPath);
        }

        [Test]
        public void CollectNullBackends_后端内初值为null的引用为null_可选件不报()
        {
            var root = new RootProbe { m_Required = new Holder(), m_Optional = new LeafProbe() };
            var findings = new List<NullBackendFinding>();

            SerializationSettingsAssetScanner.CollectNullBackends(root, "Assets/Root.asset", _ => new Holder(), findings);

            Assert.IsEmpty(findings);
        }

        [Test]
        public void CollectNullBackends_数组元素为null_报出下标()
        {
            var root = new RootProbe { m_Required = new Holder { m_Items = new ProbeBackend[] { new LeafProbe(), null } }, m_Optional = new LeafProbe() };
            var findings = new List<NullBackendFinding>();

            SerializationSettingsAssetScanner.CollectNullBackends(root, "Assets/Root.asset", _ => new Holder(), findings);

            Assert.AreEqual(1, findings.Count);
            Assert.AreEqual("m_Required.m_Items[1]", findings[0].FieldPath);
        }

        [Test]
        public void CollectNullBackends_对象图成环_不死循环且不误报()
        {
            var loop = new Holder();
            loop.m_Required = loop;
            var root = new RootProbe { m_Required = loop, m_Optional = new LeafProbe() };
            var findings = new List<NullBackendFinding>();

            SerializationSettingsAssetScanner.CollectNullBackends(root, "Assets/Root.asset", _ => new Holder(), findings);

            Assert.IsEmpty(findings);
        }

        [Test]
        public void CollectNullBackends_工程设置资产_必填后端引用不得为null()
        {
            IReadOnlyList<NullBackendFinding> invalid = SerializationBaselineGuard.FindNullBackends(
                SerializationSettingsAssetScanner.CollectNullBackends());

            Assert.IsEmpty(invalid, string.Join("; ", invalid.Select(finding => finding.AssetPath + " -> " + finding.FieldPath)));
        }
    }
}
