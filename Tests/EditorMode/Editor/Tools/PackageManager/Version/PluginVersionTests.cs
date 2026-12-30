using NUnit.Framework;
using Moirai.Atropos.PackageManager;

namespace Tools.PackageManager
{
    /// <summary>
    /// 三段版本号解析与比较的用例集。
    /// </summary>
    internal sealed class PluginVersionTests
    {
        [Test]
        public void TryParse_ShapeContract_ReturnsExpectedVerdict()
        {
            Assert.IsTrue(PluginVersion.TryParse("1.0.0", out _));
            Assert.IsTrue(PluginVersion.TryParse("22.5.11", out _));
            Assert.IsFalse(PluginVersion.TryParse("1.0", out _));
            Assert.IsFalse(PluginVersion.TryParse("1.0.0-beta", out _));
            Assert.IsFalse(PluginVersion.TryParse("1.0.0.0", out _));
            Assert.IsFalse(PluginVersion.TryParse("", out _));
            Assert.IsFalse(PluginVersion.TryParse(null, out _));
            Assert.IsFalse(PluginVersion.TryParse("a.b.c", out _));
            Assert.IsFalse(PluginVersion.TryParse(" 1.0.0", out _));
            Assert.IsFalse(PluginVersion.TryParse("+1.0.0", out _));
            Assert.IsFalse(PluginVersion.TryParse("1..0", out _));
        }

        [Test]
        public void TryParse_ThreeSegments_FillsValuesEqualityAndOrdering()
        {
            Assert.IsTrue(PluginVersion.TryParse("22.5.11", out PluginVersion parsed), "解析必须成立");
            Assert.AreEqual(22, parsed.Major);
            Assert.AreEqual(5, parsed.Minor);
            Assert.AreEqual(11, parsed.Patch);

            Assert.IsTrue(PluginVersion.TryParse("1.2.3", out PluginVersion a), "解析必须成立");
            Assert.IsTrue(PluginVersion.TryParse("1.2.3", out PluginVersion b), "解析必须成立");
            Assert.IsTrue(a >= b);
            Assert.IsTrue(a <= b);
            Assert.IsFalse(a > b);
            Assert.IsFalse(a < b);
            Assert.AreEqual(a, b);
            Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
            Assert.AreEqual("1.2.3", a.ToString());
            Assert.AreNotEqual(a, default(PluginVersion), "解析成功的值不得等于未解析的默认值");

            Assert.IsTrue(PluginVersion.TryParse("1.0.0", out PluginVersion p100));
            Assert.IsTrue(PluginVersion.TryParse("1.0.1", out PluginVersion p101));
            Assert.IsTrue(PluginVersion.TryParse("1.1.0", out PluginVersion p110));
            Assert.IsTrue(PluginVersion.TryParse("2.0.0", out PluginVersion p200));
            Assert.IsTrue(PluginVersion.TryParse("1.9.9", out PluginVersion p199));

            Assert.IsTrue(p100 < p101);
            Assert.IsTrue(p110 < p199, "次版本更大即更小");
            Assert.IsFalse(p200 < p199, "主版本更大不得判小");
#pragma warning disable CS1718 // 显式验证严格小于运算的自反性
            Assert.IsFalse(p100 < p100);
#pragma warning restore CS1718
        }
    }
}
