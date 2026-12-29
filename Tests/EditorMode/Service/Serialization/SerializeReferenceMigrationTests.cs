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

        [Test]
        public void Validate_BaselineTypeMissingWithoutMovedFrom_Fails()
        {
            IReadOnlyList<string> missing = SerializationBaselineGuard.FindUnprotectedRemovals(
                new[] { "Type.A", "Type.B" },
                new[] { "Type.A" },
                _ => false);

            Assert.AreEqual(new[] { "Type.B" }, missing, "基线类型消失且无迁移保护必须失败");
        }

        /// <summary>
        /// 原名：CollectMovedFromNames_四参重载_旧全名为命名空间点类名
        /// </summary>
        [Test]
        public void CollectMovedFromNames_FourArgOverload_UsesNamespaceDotTypeName()
        {
            ICollection<string> names = SerializationBaselineGuard.CollectMovedFromNames(new[] { typeof(RenamedBackend) });

            CollectionAssert.Contains(names, "Moirai.Atropos.Save.LegacyBackendName");
        }

        /// <summary>
        /// 原名：CollectMovedFromNames_嵌套类型_命名空间尾段视作外层类型名同样放行
        /// </summary>
        [Test]
        public void CollectMovedFromNames_NestedType_TreatsNamespaceTailAsOuterType()
        {
            ICollection<string> names = SerializationBaselineGuard.CollectMovedFromNames(new[] { typeof(RenamedNestedWindow) });

            CollectionAssert.Contains(names, "Moirai.Atropos.Editor.Outer+LegacyWindowName");
        }

        /// <summary>
        /// 原名：FindUnprotectedRemovals_改名带MovedFrom_按自述旧名放行
        /// </summary>
        [Test]
        public void FindUnprotectedRemovals_RenamedWithMovedFrom_HonorsDeclaredOldName()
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
