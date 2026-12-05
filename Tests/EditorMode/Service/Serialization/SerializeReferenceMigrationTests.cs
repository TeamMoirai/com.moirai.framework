using System.Collections.Generic;
using Moirai.Atropos.Editor;
using NUnit.Framework;
using UnityEngine.Scripting.APIUpdating;

namespace Service.Serialization
{
    /// <summary>
    /// 序列化基线守卫测试：基线类型必须仍存在或带迁移保护；新增类型直接通过。
    /// </summary>
    public class SerializeReferenceMigrationTests
    {
        [MovedFrom(true, "Moirai.Atropos.Save", "Moirai.Atropos", "LegacyBackendName")]
        private sealed class RenamedBackend
        {
        }

        [MovedFrom(true, "Moirai.Atropos.Editor.Outer", "Moirai.Atropos.Editor", "LegacyWindowName")]
        private sealed class RenamedNestedWindow
        {
        }

        [MovedFrom("Moirai.Atropos.Legacy")]
        private sealed class MovedNamespaceType
        {
        }

        private sealed class PlainType
        {
        }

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

        [Test]
        public void CollectMovedFromNames_四参重载_旧全名为命名空间点类名()
        {
            ICollection<string> names = SerializationBaselineGuard.CollectMovedFromNames(new[] { typeof(RenamedBackend) });

            CollectionAssert.Contains(names, "Moirai.Atropos.Save.LegacyBackendName");
        }

        [Test]
        public void CollectMovedFromNames_嵌套类型_命名空间尾段视作外层类型名同样放行()
        {
            ICollection<string> names = SerializationBaselineGuard.CollectMovedFromNames(new[] { typeof(RenamedNestedWindow) });

            CollectionAssert.Contains(names, "Moirai.Atropos.Editor.Outer+LegacyWindowName");
        }

        [Test]
        public void CollectMovedFromNames_仅命名空间重载_旧全名取现类名()
        {
            ICollection<string> names = SerializationBaselineGuard.CollectMovedFromNames(new[] { typeof(MovedNamespaceType) });

            CollectionAssert.Contains(names, "Moirai.Atropos.Legacy." + nameof(MovedNamespaceType));
        }

        [Test]
        public void CollectMovedFromNames_未标注类型_不出旧名()
        {
            Assert.IsEmpty(SerializationBaselineGuard.CollectMovedFromNames(new[] { typeof(PlainType) }));
        }

        [Test]
        public void FindUnprotectedRemovals_改名带MovedFrom_按自述旧名放行()
        {
            ICollection<string> movedFrom = SerializationBaselineGuard.CollectMovedFromNames(new[] { typeof(RenamedBackend) });

            IReadOnlyList<string> missing = SerializationBaselineGuard.FindUnprotectedRemovals(
                new[] { "Moirai.Atropos.Save.LegacyBackendName" },
                new[] { typeof(RenamedBackend).FullName },
                movedFrom.Contains);

            Assert.IsEmpty(missing, "带 [MovedFrom] 的改名不得判为无保护");
        }
    }
}
