using System.Collections.Generic;
using Moirai.Atropos.Editor;
using NUnit.Framework;

namespace Service.Serialization
{
    /// <summary>
    /// AOT 覆盖校验测试：清单中每个类型所属程序集须被 link.xml 覆盖，否则高裁剪下托管引用失效。
    /// </summary>
    public class SerializationAotCoverageTests
    {
        [Test]
        public void Validate_AllAssembliesCovered_Passes()
        {
            var findings = new[]
            {
                new SerializationAotCoverageValidator.CoverageFinding("Moirai.Atropos", true),
                new SerializationAotCoverageValidator.CoverageFinding("Moirai.Lachesis", true)
            };

            IReadOnlyList<SerializationAotCoverageValidator.CoverageFinding> invalid =
                SerializationAotCoverageValidator.FindUncovered(findings);

            Assert.IsEmpty(invalid);
        }

        [Test]
        public void Validate_UncoveredAssembly_ReportsAssemblyName()
        {
            var findings = new[]
            {
                new SerializationAotCoverageValidator.CoverageFinding("Moirai.GameProto", false)
            };

            IReadOnlyList<SerializationAotCoverageValidator.CoverageFinding> invalid =
                SerializationAotCoverageValidator.FindUncovered(findings);

            Assert.AreEqual(1, invalid.Count);
            Assert.AreEqual("Moirai.GameProto", invalid[0].AssemblyName);
        }
    }
}
