using System.Collections.Generic;
using Moirai.Atropos.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Service.Serialization
{
    /// <summary>
    /// 序列化 manifest 测试：DTO 往返稳定、清单生成去重排序、构建校验能读取清单并比对。
    /// </summary>
    public class SerializationManifestTests
    {
        [Test]
        public void SaveAndLoadManifest_RoundTrip()
        {
            string path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), "moirai-manifest-roundtrip-" + System.Guid.NewGuid().ToString("N") + ".json");
            var source = new SerializationManifest(2, "2026-12-04", new[] { "Type.A", "Type.B" });

            try
            {
                SerializationManifestScanner.SaveManifest(source, path);
                SerializationManifest loaded = SerializationManifestScanner.LoadManifest(path);

                Assert.AreEqual(source.Version, loaded.Version);
                Assert.AreEqual(source.GeneratedAt, loaded.GeneratedAt);
                CollectionAssert.AreEqual(source.Types, loaded.Types);
            }
            finally
            {
                if (System.IO.File.Exists(path))
                {
                    System.IO.File.Delete(path);
                }
            }
        }

        [Test]
        public void FindDuplicateMigratorIds_TwoTypesSameId_ReportsCollision()
        {
            var winners = new[]
            {
                new MigratorEntry { TypeName = "M.A", MigratorId = "1>2#0" },
                new MigratorEntry { TypeName = "M.B", MigratorId = "1>2#0" },
            };

            IReadOnlyList<string> problems = SerializationBaselineGuard.FindDuplicateMigratorIds(winners);

            Assert.AreEqual(1, problems.Count, "默认兜底 ID 撞号须在发布账中阻断");
        }

        [Test]
        public void FindBackendIdProblems_TypeReassigned_ReturnsReassignment()
        {
            var baseline = new[]
            {
                new SaveBackendEntry { TypeName = "S.Json", BackendId = 1 },
                new SaveBackendEntry { TypeName = "S.Binary", BackendId = 2 },
            };
            var current = new[]
            {
                new SaveBackendEntry { TypeName = "S.Json", BackendId = 2 },
                new SaveBackendEntry { TypeName = "S.Binary", BackendId = 1 },
            };

            IReadOnlyList<string> problems = SerializationBaselineGuard.FindBackendIdProblems(baseline, current);

            Assert.IsTrue(problems.Count > 0, "类型 ↔ BackendId 历史改号必须阻断");
        }

    }
}
