using Moirai.Atropos.Editor;
using NUnit.Framework;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Service.Serialization
{
    /// <summary>
    /// 构建档严格模式：发布构建默认阻断，开发构建默认告警，环境变量可覆写。
    /// </summary>
    public class BuildStrictModeTests
    {
        private const string ENV = SerializationBaselineBuildValidator.STRICT_ENVIRONMENT_VARIABLE;

        [SetUp]
        public void SetUp()
        {
            System.Environment.SetEnvironmentVariable(ENV, null);
        }

        [TearDown]
        public void TearDown()
        {
            System.Environment.SetEnvironmentVariable(ENV, null);
        }

        [Test]
        public void IsStrict_NullReport_DefaultsToStrict()
        {
            Assert.IsTrue(SerializationBaselineBuildValidator.IsStrict(null));
        }

        [Test]
        public void IsStrict_EnvZero_ForcesNonStrict()
        {
            System.Environment.SetEnvironmentVariable(ENV, "0");
            Assert.IsFalse(SerializationBaselineBuildValidator.IsStrict(null));
        }

        [Test]
        public void IsStrict_EnvOne_ForcesStrict()
        {
            System.Environment.SetEnvironmentVariable(ENV, "1");
            Assert.IsTrue(SerializationBaselineBuildValidator.IsStrict(null));
        }

        [Test]
        public void MissingBaseline_StrictMode_BlocksBuild()
        {
            Assert.IsTrue(SerializationBaselineBuildValidator.ShouldBlockOnMissingBaseline(strict: true),
                "严格模式缺宿主基线必须阻断，不能只告警跳过——UPM/Git 安装形态会整段漏检");
        }

        [Test]
        public void MissingBaseline_DevMode_WarnsOnly()
        {
            Assert.IsFalse(SerializationBaselineBuildValidator.ShouldBlockOnMissingBaseline(strict: false),
                "开发构建首次运行允许无基线，仅告警");
        }
    }
}
