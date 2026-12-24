using System.Collections.Generic;
using Moirai.Atropos.Editor;
using NUnit.Framework;

namespace Service.Serialization
{
    /// <summary>
    /// link.xml 覆盖判定：只有 .xml 且含 assembly fullname 的条目算覆盖，备份文件不算。
    /// </summary>
    public class LinkXmlCoverageTests
    {
        [Test]
        public void TemplateGameModules_ShipLinkXmlCoveringOwnAssembly()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(Moirai.Atropos.GameApp).Assembly);
            Assert.IsNotNull(info, "应解析到 Moirai 包根路径");

            foreach (var pair in new[] { ("GameLogic", "Moirai.GameLogic"), ("GameProto", "Moirai.GameProto") })
            {
                string moduleDir = System.IO.Path.Combine(info.resolvedPath,
                    "Templates~", "@Requirements", "Scripts", pair.Item1);
                Assert.IsTrue(System.IO.Directory.Exists(moduleDir), $"模板目录不存在：{moduleDir}");

                var declared = new HashSet<string>(System.StringComparer.Ordinal);
                foreach (string file in System.IO.Directory.GetFiles(moduleDir, "link.xml", System.IO.SearchOption.AllDirectories))
                {
                    foreach (string assemblyName in LinkXmlCoverageParser.ParseAssemblies(System.IO.File.ReadAllText(file)))
                        declared.Add(assemblyName);
                }

                Assert.IsTrue(declared.Contains(pair.Item2),
                    $"模板模块 {pair.Item1} 必须在随附 link.xml 中覆盖自身程序集 {pair.Item2}，否则新装工程触发 AOT 覆盖门禁失败");
            }
        }

        [Test]
        public void Parse_ValidLinkXml_ExtractsAssemblyNames()
        {
            const string xml = @"<linker>
  <assembly fullname=""Moirai.Atropos"" preserve=""all""/>
  <assembly fullname=""Moirai.Plugin.ZString"">
    <type fullname=""Some.Type"" preserve=""all""/>
  </assembly>
</linker>";

            IReadOnlyList<string> assemblies = LinkXmlCoverageParser.ParseAssemblies(xml);

            CollectionAssert.AreEqual(
                new[] { "Moirai.Atropos", "Moirai.Plugin.ZString" }, assemblies);
        }

        [Test]
        public void Parse_IgnoresCommentsAndMalformedEntries()
        {
            const string xml = @"<linker>
  <!-- <assembly fullname=""Commented.Out"" preserve=""all""/> -->
  <assembly preserve=""all""/>
  <assembly fullname=""Valid.Assembly"" preserve=""all""/>
</linker>";

            IReadOnlyList<string> assemblies = LinkXmlCoverageParser.ParseAssemblies(xml);

            CollectionAssert.AreEqual(new[] { "Valid.Assembly" }, assemblies);
        }

        [Test]
        public void Parse_NullOrEmpty_ReturnsEmpty()
        {
            Assert.IsEmpty(LinkXmlCoverageParser.ParseAssemblies(null));
            Assert.IsEmpty(LinkXmlCoverageParser.ParseAssemblies(string.Empty));
        }

        [Test]
        public void CollectDeclarations_GroupsAssembliesAcrossFiles()
        {
            string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                "moirai-linkxml-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tempDir);
            try
            {
                string a = System.IO.Path.Combine(tempDir, "a", "link.xml");
                string b = System.IO.Path.Combine(tempDir, "b", "link.xml");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(a));
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(b));
                System.IO.File.WriteAllText(a,
                    "<linker><assembly fullname=\"Moirai.Atropos\" preserve=\"all\"/></linker>");
                System.IO.File.WriteAllText(b,
                    "<linker><assembly fullname=\"Moirai.Lachesis\" preserve=\"all\"/></linker>");

                IReadOnlyList<LinkXmlCoverageParser.AssemblyCoverage> declarations =
                    LinkXmlCoverageParser.CollectDeclarations(new[] { a, b });

                Assert.AreEqual(2, declarations.Count);
                bool hasAtropos = false;
                bool hasLachesis = false;
                foreach (LinkXmlCoverageParser.AssemblyCoverage d in declarations)
                {
                    hasAtropos |= d.AssemblyName == "Moirai.Atropos";
                    hasLachesis |= d.AssemblyName == "Moirai.Lachesis";
                }

                Assert.IsTrue(hasAtropos, "应收集到 Moirai.Atropos 的声明");
                Assert.IsTrue(hasLachesis, "应收集到 Moirai.Lachesis 的声明");
            }
            finally
            {
                if (System.IO.Directory.Exists(tempDir))
                {
                    System.IO.Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void ScanProjectLinkXml_FindsFrameworkCoverage()
        {
            IReadOnlyList<string> paths = LinkXmlCoverageParser.FindProjectLinkXmlPaths();

            Assert.IsNotEmpty(paths, "工程内应存在 link.xml");
            bool frameworkCovered = false;
            foreach (string path in paths)
            {
                if (path.Replace('\\', '/').EndsWith("/com.moirai.framework/Runtime/link.xml"))
                {
                    frameworkCovered = true;
                }
            }

            Assert.IsTrue(frameworkCovered, "应发现 framework 的 Runtime/link.xml");
        }

        [Test]
        public void IsTypePreserved_PreserveNothing_NotCovered()
        {
            const string xml = @"<linker><assembly fullname=""Moirai.Atropos"" preserve=""nothing""/></linker>";

            Assert.IsFalse(LinkXmlCoverageParser.IsTypePreserved(xml, "Moirai.Atropos", "Moirai.Atropos.SomeType"));
        }

        [Test]
        public void IsTypePreserved_UnrelatedType_NotCovered()
        {
            const string xml = @"<linker><assembly fullname=""Moirai.Atropos"">
  <type fullname=""Moirai.Atropos.OtherType"" preserve=""all""/>
</assembly></linker>";

            Assert.IsFalse(LinkXmlCoverageParser.IsTypePreserved(xml, "Moirai.Atropos", "Moirai.Atropos.SomeType"));
        }

        [Test]
        public void IsTypePreserved_AssemblyPreserveAll_Covered()
        {
            const string xml = @"<linker><assembly fullname=""Moirai.Atropos"" preserve=""all""/></linker>";

            Assert.IsTrue(LinkXmlCoverageParser.IsTypePreserved(xml, "Moirai.Atropos", "Moirai.Atropos.SomeType"));
        }

        [Test]
        public void IsTypePreserved_MatchingType_Covered()
        {
            const string xml = @"<linker><assembly fullname=""Moirai.Atropos"">
  <type fullname=""Moirai.Atropos.SomeType"" preserve=""all""/>
</assembly></linker>";

            Assert.IsTrue(LinkXmlCoverageParser.IsTypePreserved(xml, "Moirai.Atropos", "Moirai.Atropos.SomeType"));
        }

        [Test]
        public void FindUncovered_OnlyXmlFilesCount()
        {
            var declarations = new[]
            {
                new LinkXmlCoverageParser.AssemblyCoverage("Moirai.Atropos", new[] { "Runtime/link.xml" }),
                new LinkXmlCoverageParser.AssemblyCoverage("Moirai.GameProto",
                    new[] { "Runtime/link.xml.backup.txt", "Runtime/link.xml.bak" })
            };

            IReadOnlyList<LinkXmlCoverageParser.AssemblyCoverage> uncovered =
                LinkXmlCoverageParser.FindUncovered(declarations, LinkXmlCoverageParser.IsEffectiveLinkXml);

            Assert.AreEqual(1, uncovered.Count);
            Assert.AreEqual("Moirai.GameProto", uncovered[0].AssemblyName);
        }
    }
}
