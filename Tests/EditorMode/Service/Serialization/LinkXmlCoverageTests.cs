using System.Collections.Generic;
using Moirai.Atropos.Editor;
using NUnit.Framework;
using Moirai.Atropos;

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
        public void IsTypePreserved_AssemblyPreserveAll_Covered()
        {
            const string xml = @"<linker><assembly fullname=""Moirai.Atropos"" preserve=""all""/></linker>";

            Assert.IsTrue(LinkXmlCoverageParser.IsTypePreserved(xml, "Moirai.Atropos", "Moirai.Atropos.SomeType"));
        }

    }
}
