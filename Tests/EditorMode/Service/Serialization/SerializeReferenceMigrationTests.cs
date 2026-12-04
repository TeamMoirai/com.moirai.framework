using System.Collections.Generic;
using Moirai.Atropos.Editor;
using NUnit.Framework;

namespace Service.Serialization
{
    /// <summary>
    /// 序列化基线守卫测试：基线类型必须仍存在或带迁移保护；新增类型直接通过。
    /// </summary>
    public class SerializeReferenceMigrationTests
    {
        [Test]
        public void Validate_BaselineTypeStillPresent_Passes()
        {
            IReadOnlyList<string> missing = SerializationBaselineGuard.FindUnprotectedRemovals(
                new[] { "Type.A", "Type.B" },
                new[] { "Type.A", "Type.B", "Type.C" },
                _ => false);

            Assert.IsEmpty(missing);
        }

        [Test]
        public void Validate_BaselineTypeMissingWithoutMovedFrom_Fails()
        {
            IReadOnlyList<string> missing = SerializationBaselineGuard.FindUnprotectedRemovals(
                new[] { "Type.A", "Type.B" },
                new[] { "Type.A" },
                _ => false);

            Assert.AreEqual(new[] { "Type.B" }, missing, "基线类型消失且无迁移保护必须失败");
        }

        [Test]
        public void Validate_BaselineTypeMissingWithMovedFrom_Passes()
        {
            IReadOnlyList<string> missing = SerializationBaselineGuard.FindUnprotectedRemovals(
                new[] { "Type.A", "Type.B" },
                new[] { "Type.A" },
                oldName => oldName == "Type.B");

            Assert.IsEmpty(missing, "[MovedFrom] 指向旧名时应放行");
        }

        [Test]
        public void Validate_EmptyBaseline_Passes()
        {
            IReadOnlyList<string> missing = SerializationBaselineGuard.FindUnprotectedRemovals(
                new string[0], new[] { "Type.A" }, _ => false);
            Assert.IsEmpty(missing);
        }
    }
}
