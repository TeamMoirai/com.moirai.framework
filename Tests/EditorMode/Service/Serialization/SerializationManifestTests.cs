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
        public void LoadManifest_MissingFile_ReturnsNull()
        {
            string path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), "moirai-manifest-missing-" + System.Guid.NewGuid().ToString("N") + ".json");

            Assert.IsNull(SerializationManifestScanner.LoadManifest(path));
        }
    }
}
