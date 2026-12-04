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
