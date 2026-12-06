using System.Collections.Generic;
using Moirai.Atropos.Editor;
using Moirai.Atropos.Save;
using NUnit.Framework;
using UnityEngine;

namespace Service.Serialization
{
    /// <summary>
    /// 兼容门对账验收（方案 W6.1/W6.3）：迁移器稳定 ID 缩小阻断；[SaveData] 块键缩小告警级；热更程序集序列化器判定；入库基线对当前工程全量对账。
    /// </summary>
    public class SerializationCompatibilityGateTests
    {
        [Test]
        public void FindMissingMigratorIds_RemovedId_IsReported()
        {
            IReadOnlyList<string> missing = SerializationBaselineGuard.FindMissingMigratorIds(
                new[] { "profile_1_2", "legacy_2_3" }, new[] { "profile_1_2" });

            CollectionAssert.AreEqual(new[] { "legacy_2_3" }, missing, "基线有当前无的稳定 ID 必须上报（旧档历史无法对账）");
        }

        [Test]
        public void FindMissingMigratorIds_AddedId_IsAllowed()
        {
            IReadOnlyList<string> missing = SerializationBaselineGuard.FindMissingMigratorIds(
                new[] { "profile_1_2" }, new[] { "profile_1_2", "profile_2_3" });

            Assert.IsEmpty(missing, "新增迁移器允许（W6.1：新增一律放行）");
        }

        [Test]
        public void FindMissingMigratorIds_EmptyBaseline_Passes()
        {
            Assert.IsEmpty(SerializationBaselineGuard.FindMissingMigratorIds(new string[0], new[] { "x" }));
        }

        [Test]
        public void FindRemovedSaveDataKeys_RemovedKey_IsReported()
        {
            IReadOnlyList<string> removed = SerializationBaselineGuard.FindRemovedSaveDataKeys(
                new[] { "profile", "hero" }, new[] { "profile" });

            CollectionAssert.AreEqual(new[] { "hero" }, removed, "块键缩小上报（告警级：旧档孤儿块）");
        }

        [Test]
        public void FindRemovedSaveDataKeys_UnchangedOrGrown_Passes()
        {
            Assert.IsEmpty(SerializationBaselineGuard.FindRemovedSaveDataKeys(
                new[] { "profile" }, new[] { "profile", "hero" }));
        }

        [Test]
        public void FindAdditions_NewDeclarations_AreReportedSorted()
        {
            IReadOnlyList<string> additions = SerializationBaselineGuard.FindAdditions(
                new[] { "Moirai.Old.A", "Moirai.Old.B" },
                new[] { "Moirai.New.Z", "Moirai.Old.A", "Moirai.New.M", "Moirai.New.Z" });

            CollectionAssert.AreEqual(new[] { "Moirai.New.M", "Moirai.New.Z" }, additions, "基线无而当前有的类型按序上报（自动重建判据输入）");
        }

        [Test]
        public void FindAdditions_UnchangedOrShrunk_IsEmpty()
        {
            Assert.IsEmpty(SerializationBaselineGuard.FindAdditions(
                new[] { "Moirai.A", "Moirai.B" }, new[] { "Moirai.A" }), "删除走未受保护判定，不进新增集合");
        }

        [Test]
        public void FindAdditions_NullOrEmptyEntries_AreSkipped()
        {
            IReadOnlyList<string> additions = SerializationBaselineGuard.FindAdditions(
                new[] { "Moirai.A" }, new[] { null, "", "Moirai.A", "Moirai.A", "Moirai.B" });

            CollectionAssert.AreEqual(new[] { "Moirai.B" }, additions, "空名与重复项跳过不抛");
        }

        /// <summary>
        /// 发布出口的 manifest 兼容检查随 L1 执行（方案 §8.2 第 6 项补守卫）：入库基线 × 当前工程全量对账，判据同玩家构建预处理器（Audit），不必出包。
        /// </summary>
        [Test]
        public void Audit_CommittedBaseline_MatchesCurrentDeclaration()
        {
            SerializationManifest baseline = SerializationManifestScanner.LoadManifest(
                SerializationManifestScanner.BASELINE_PATH);
            Assert.IsNotNull(baseline, "入库基线缺失：先经菜单重建并提交 serialization-manifest.baseline.json");

            BaselineAuditResult audit = SerializationBaselineBuildValidator.Audit(baseline);

            Assert.IsEmpty(audit.Problems, "阻断级问题： " + string.Join(" | ", audit.Problems));
            Assert.IsEmpty(audit.Warnings, "告警级发现： " + string.Join(" | ", audit.Warnings));
            Assert.IsEmpty(audit.Additions, "基线落后于当前声明面（纯新增）： " + string.Join(", ", audit.Additions)
                + " —— 重建基线并随本变更入库");
        }

        [Test]
        public void FindHotUpdateViolations_SerializerInHotUpdateAssembly_IsReported()
        {
            // 纯集合判定：把桩所在测试程序集列入热更名单即触发违规
            IReadOnlyList<string> violations = SaveBackendAotGate.FindHotUpdateViolations(
                new[] { typeof(GateProbeSerializer) }, new[] { "Moirai.Atropos.Tests.EditorMode" });

            Assert.AreEqual(1, violations.Count, "热更程序集内的序列化器必须阻断（AOT 侧读档前无法解析）");
            StringAssert.Contains("Moirai.Atropos.Tests.EditorMode", violations[0]);
        }

        [Test]
        public void FindHotUpdateViolations_SerializerInAotAssembly_IsExempt()
        {
            IReadOnlyList<string> violations = SaveBackendAotGate.FindHotUpdateViolations(
                new[] { typeof(GateProbeSerializer) }, new[] { "Moirai.GameLogic" });

            Assert.IsEmpty(violations, "不在热更名单内的程序集豁免");
        }

        [Test]
        public void FindHotUpdateViolations_NoHybridCLR_AllExempt()
        {
            IReadOnlyList<string> violations = SaveBackendAotGate.FindHotUpdateViolations(
                new[] { typeof(GateProbeSerializer) }, new string[0]);

            Assert.IsEmpty(violations, "未装 HybridCLR（空热更名单）时全部豁免");
        }

        [Test]
        public void FindHotUpdateViolations_NullType_IsSkipped()
        {
            IReadOnlyList<string> violations = SaveBackendAotGate.FindHotUpdateViolations(
                new System.Type[] { null }, new[] { "Moirai.Atropos.Tests.EditorMode" });

            Assert.IsEmpty(violations, "null 类型跳过不抛");
        }

        /// <summary>违规判定桩（非 [Serializable]：避免被 ProviderDropdown 类型扫描收进生产资产候选）。</summary>
        private sealed class GateProbeSerializer : ISaveSerializer
        {
            public ushort BackendId => 2001;
            public byte[] Serialize<T>(T data) => System.Array.Empty<byte>();
            public T Deserialize<T>(byte[] bytes) => default;
        }
    }
}
