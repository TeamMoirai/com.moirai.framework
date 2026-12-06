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
        public void Manifest_RoundTrip_PreservesVersionAndTypes()
        {
            var source = new SerializationManifest(2, "2026-12-04", new[] { "Type.A", "Type.B" });

            string json = UnityEngine.JsonUtility.ToJson(source);
            SerializationManifest parsed = UnityEngine.JsonUtility.FromJson<SerializationManifest>(json);

            Assert.AreEqual(2, parsed.Version);
            Assert.AreEqual("2026-12-04", parsed.GeneratedAt);
            CollectionAssert.AreEqual(new[] { "Type.A", "Type.B" }, parsed.Types);
        }

        [Test]
        public void ManifestV3_RoundTrip_PreservesSaveDomainSections()
        {
            var source = new SerializationManifest(3, "2026-12-04",
                new[] { "Type.A" },
                new[] { new SaveBackendEntry { TypeName = "S.Json", BackendId = 0 } },
                new[] { new SaveDataTypeEntry { Key = "profile", Version = 1, TypeName = "D.Profile" } },
                new[] { new MigratorEntry { TypeName = "M.Profile", MigratorId = "profile_1_2", FromVersion = 1, ToVersion = 2 } });

            string json = UnityEngine.JsonUtility.ToJson(source);
            SerializationManifest parsed = UnityEngine.JsonUtility.FromJson<SerializationManifest>(json);

            Assert.AreEqual(3, parsed.Version);
            Assert.AreEqual(1, parsed.SaveBackends.Count);
            Assert.AreEqual("S.Json", parsed.SaveBackends[0].TypeName);
            Assert.AreEqual(0, parsed.SaveBackends[0].BackendId);
            Assert.AreEqual(1, parsed.SaveDataTypes.Count);
            Assert.AreEqual("profile", parsed.SaveDataTypes[0].Key);
            Assert.AreEqual("D.Profile", parsed.SaveDataTypes[0].TypeName);
            Assert.AreEqual("profile_1_2", parsed.Migrators[0].MigratorId);
            Assert.AreEqual(1, parsed.Migrators[0].FromVersion);
            Assert.AreEqual(2, parsed.Migrators[0].ToVersion);
        }

        [Test]
        public void BuildManifest_SortsSaveDomainEntriesByTypeName()
        {
            SerializationManifest manifest = SerializationManifestScanner.BuildManifest(
                new[] { "Type.A" }, "2026-12-04",
                new[] { new SaveBackendEntry { TypeName = "B.Z", BackendId = 1 }, new SaveBackendEntry { TypeName = "B.A", BackendId = 0 } },
                null,
                new[] { new MigratorEntry { TypeName = "M.B", MigratorId = "id_b", FromVersion = 1, ToVersion = 2 }, new MigratorEntry { TypeName = "M.A", MigratorId = "id_a", FromVersion = 2, ToVersion = 3 } });

            Assert.AreEqual("B.A", manifest.SaveBackends[0].TypeName, "后端条目按类型名排序");
            Assert.AreEqual("M.A", manifest.Migrators[0].TypeName, "迁移器条目按类型名排序");
        }

        [Test]
        public void MigratorEntry_NullId_SerializesAsEmpty()
        {
            var source = new SerializationManifest(3, "2026-12-04", new[] { "T" }, null, null,
                new[] { new MigratorEntry { TypeName = "M.X", MigratorId = null, FromVersion = 1, ToVersion = 2 } });

            SerializationManifest parsed = UnityEngine.JsonUtility.FromJson<SerializationManifest>(UnityEngine.JsonUtility.ToJson(source));

            Assert.AreEqual(string.Empty, parsed.Migrators[0].MigratorId, "JsonUtility 把 null 存为空串——对账面按空 ID 过滤");
        }

        [Test]
        public void BuildManifest_DeduplicatesAndSortsTypes()
        {
            SerializationManifest manifest = SerializationManifestScanner.BuildManifest(
                new[] { "Type.C", "Type.A", "Type.C", "Type.B" }, "2026-12-04");

            Assert.AreEqual(SerializationManifest.CURRENT_VERSION, manifest.Version);
            CollectionAssert.AreEqual(new[] { "Type.A", "Type.B", "Type.C" }, manifest.Types);
        }

        [Test]
        public void BuildManifest_NullTypes_Throws()
        {
            Assert.Throws<System.ArgumentNullException>(
                () => SerializationManifestScanner.BuildManifest(null, "2026-12-04"));
        }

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
        public void GetSerializeReferenceElementType_List_ReturnsElementType()
        {
            Assert.AreEqual(typeof(string),
                SerializationManifestScanner.GetSerializeReferenceElementType(typeof(List<string>)),
                "List<T> 须展开到元素类型，否则清单采集只扫到集合类型本身");
            Assert.AreEqual(typeof(string),
                SerializationManifestScanner.GetSerializeReferenceElementType(typeof(string[])),
                "数组口径保持不变");
            Assert.AreEqual(typeof(string),
                SerializationManifestScanner.GetSerializeReferenceElementType(typeof(string)),
                "非集合原样返回");
        }

        [Test]
        public void ResolveMigratorId_NoExplicitId_UsesDefaultEdgeAndPriority()
        {
            Assert.AreEqual("1>2#0",
                Moirai.Atropos.Save.SaveMigrationManager.ResolveMigratorId(1, 2, 0, null));
            Assert.AreEqual("profile_1_2",
                Moirai.Atropos.Save.SaveMigrationManager.ResolveMigratorId(1, 2, 0, "profile_1_2"));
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

        [Test]
        public void FindBackendIdProblems_CurrentDuplicateIds_ReturnsConflict()
        {
            var baseline = new[] { new SaveBackendEntry { TypeName = "S.Json", BackendId = 1 } };
            var current = new[]
            {
                new SaveBackendEntry { TypeName = "S.Json", BackendId = 1 },
                new SaveBackendEntry { TypeName = "S.Binary", BackendId = 1 },
            };

            IReadOnlyList<string> problems = SerializationBaselineGuard.FindBackendIdProblems(baseline, current);

            Assert.IsTrue(problems.Count > 0, "当前声明全局重号必须阻断，不得依赖初始化顺序");
        }

        [Test]
        public void LoadManifest_MissingFile_ReturnsNull()
        {
            string path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), "moirai-manifest-missing-" + System.Guid.NewGuid().ToString("N") + ".json");

            Assert.IsNull(SerializationManifestScanner.LoadManifest(path));
        }
    }
}
