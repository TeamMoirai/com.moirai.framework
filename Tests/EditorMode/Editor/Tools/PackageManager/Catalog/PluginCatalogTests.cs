using System;
using System.Collections.Generic;
using Moirai.Atropos.PackageManager;
using NUnit.Framework;

namespace Tools.PackageManager
{
    /// <summary>
    /// 分支树到插件目录的发现用例集，取文走委托注入因此不碰 git。
    /// </summary>
    internal sealed class PluginCatalogTests
    {
        private const string BlackboardJson =
            "{\"id\":\"blackboard\",\"name\":\"Blackboard\",\"function\":\"Data\",\"description\":\"d\"," +
            "\"author\":\"a\",\"version\":\"0.1.0\",\"minUnityVersion\":\"2022.3.0\"," +
            "\"minFrameworkVersion\":\"1.1.0\"," +
            "\"tags\":[\"MOIRAI_BLACKBOARD\"],\"dependencies\":[],\"upmDependencies\":[]}";

        private const string LedgerJson =
            "{\"id\":\"ledger\",\"name\":\"Ledger\",\"function\":\"Data\",\"description\":\"d\"," +
            "\"author\":\"a\",\"version\":\"0.2.0\",\"minUnityVersion\":\"2022.3.0\"," +
            "\"minFrameworkVersion\":\"1.1.0\"," +
            "\"tags\":[],\"dependencies\":[],\"upmDependencies\":[]}";

        private const string PipelineJson =
            "{\"id\":\"pipeline\",\"name\":\"Unity Pipeline\",\"function\":\"AI 辅助\",\"description\":\"d\"," +
            "\"author\":\"a\",\"version\":\"1.0.1\",\"minUnityVersion\":\"2022.3.12\"," +
            "\"minFrameworkVersion\":\"1.1.0\"," +
            "\"tags\":[],\"dependencies\":[],\"upmDependencies\":[]}";

        private static Func<string, string> BlobOf(params KeyValuePair<string, string>[] entries)
        {
            var table = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> entry in entries) table[entry.Key] = entry.Value;
            return path => table.TryGetValue(path, out string text) ? text : null;
        }

        private static KeyValuePair<string, string> At(string path, string text)
        {
            return new KeyValuePair<string, string>(path, text);
        }

        /// <summary>
        /// 宿主目录可以带一个 <c>~</c>：Unity 对 <c>~</c> 结尾的目录视而不见，分支被直接检出成嵌入包时它不会被编译。
        /// </summary>
        [Test]
        public void Build_SingleManifestUnderIdOrTildeFolder_ParsesItWithSourcePath()
        {
            PluginCatalogResult result = PluginCatalog.Build(new[] { "blackboard/blackboard.plugin.json" },
                BlobOf(At("blackboard/blackboard.plugin.json", BlackboardJson)));

            Assert.IsEmpty(result.Errors, string.Join(" | ", result.Errors));
            Assert.AreEqual(1, result.Manifests.Count);
            Assert.AreEqual("blackboard", result.Manifests[0].id);
            Assert.AreEqual("blackboard/blackboard.plugin.json", result.Manifests[0].m_SourceTreePath);
            Assert.IsTrue(result.ById.TryGetValue("blackboard", out PluginManifest byId));
            Assert.AreSame(result.Manifests[0], byId);
            Assert.IsTrue(result.TryGetSourceFolder("blackboard", out string plain));
            Assert.AreEqual("blackboard", plain);
            Assert.IsFalse(result.TryGetSourceFolder("ledger", out string unknown), "目录里没有的 id 取不到");
            Assert.IsNull(unknown);

            PluginCatalogResult hidden = PluginCatalog.Build(new[] { "pipeline~/pipeline.plugin.json" },
                BlobOf(At("pipeline~/pipeline.plugin.json", PipelineJson)));

            Assert.IsEmpty(hidden.Errors, string.Join(" | ", hidden.Errors));
            Assert.AreEqual(1, hidden.Manifests.Count);
            Assert.AreEqual("pipeline", hidden.Manifests[0].id);
            Assert.AreEqual("pipeline~/pipeline.plugin.json", hidden.Manifests[0].m_SourceTreePath);
            Assert.AreEqual("pipeline~", hidden.Manifests[0].SourceFolder, "宿主目录按来源路径的父目录取，~ 原样保留");
            Assert.IsTrue(hidden.TryGetSourceFolder("pipeline", out string hiddenFolder), "带 ~ 的宿主目录原样交出");
            Assert.AreEqual("pipeline~", hiddenFolder);
        }

        [Test]
        public void Build_SameIdTwice_ReportsConflictAndKeepsNeither()
        {
            PluginCatalogResult nested = PluginCatalog.Build(new[]
            {
                "blackboard/blackboard.plugin.json", "nested/blackboard/blackboard.plugin.json"
            }, BlobOf(At("blackboard/blackboard.plugin.json", BlackboardJson),
                At("nested/blackboard/blackboard.plugin.json", BlackboardJson)));

            Assert.IsEmpty(nested.Manifests, "撞名的两边都不算可装");
            Assert.IsFalse(nested.ById.ContainsKey("blackboard"));
            Assert.AreEqual(1, nested.Errors.Count, string.Join(" | ", nested.Errors));
            StringAssert.Contains("blackboard", nested.Errors[0]);

            PluginCatalogResult plainAndTilde = PluginCatalog.Build(new[]
            {
                "pipeline/pipeline.plugin.json", "pipeline~/pipeline.plugin.json"
            }, BlobOf(At("pipeline/pipeline.plugin.json", PipelineJson),
                At("pipeline~/pipeline.plugin.json", PipelineJson)));

            Assert.IsEmpty(plainAndTilde.Manifests, "两种合法写法同时在场等于两个同名包，两边都不该被当成可装");
            Assert.IsFalse(plainAndTilde.ById.ContainsKey("pipeline"));
            Assert.AreEqual(1, plainAndTilde.Errors.Count, string.Join(" | ", plainAndTilde.Errors));
            StringAssert.Contains("pipeline~/pipeline.plugin.json", plainAndTilde.Errors[0]);
        }

        [Test]
        public void Build_BrokenOrMismatchedManifest_ReportsPerFileAndContinuesScanning()
        {
            PluginCatalogResult broken = PluginCatalog.Build(new[]
            {
                "ledger/ledger.plugin.json", "blackboard/blackboard.plugin.json"
            }, BlobOf(At("ledger/ledger.plugin.json", LedgerJson), At("blackboard/blackboard.plugin.json", "{坏 JSON")));

            Assert.AreEqual(1, broken.Manifests.Count, "坏一格不清盘");
            Assert.AreEqual("ledger", broken.Manifests[0].id);
            Assert.AreEqual(1, broken.Errors.Count);
            StringAssert.Contains("blackboard/blackboard.plugin.json", broken.Errors[0]);

            PluginCatalogResult missing = PluginCatalog.Build(new[]
            {
                "ledger/ledger.plugin.json", "blackboard/blackboard.plugin.json"
            }, BlobOf(At("ledger/ledger.plugin.json", LedgerJson)));

            Assert.AreEqual(1, missing.Manifests.Count);
            Assert.AreEqual(1, missing.Errors.Count, string.Join(" | ", missing.Errors));
            StringAssert.Contains("blackboard/blackboard.plugin.json", missing.Errors[0]);

            PluginCatalogResult mismatched = PluginCatalog.Build(new[] { "board/blackboard.plugin.json" },
                BlobOf(At("board/blackboard.plugin.json", BlackboardJson)));

            Assert.IsEmpty(mismatched.Manifests);
            Assert.AreEqual(1, mismatched.Errors.Count, string.Join(" | ", mismatched.Errors));
            StringAssert.Contains("board/blackboard.plugin.json", mismatched.Errors[0]);
        }
    }
}
