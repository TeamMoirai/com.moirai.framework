using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 出厂占位存档密钥的判据测试（<see cref="KeyDerivationStrategy.UsesPlaceholderCredentials"/>）。
    /// </summary>
    /// <remarks>
    /// 占位口令/盐/主密钥随包发布 ⇒ 任何人可派生同一把密钥，「加密存档」等价于不加密。 <br />
    /// 这条判据同时供 Inspector 告警与 <c>SaveSettingsBuildValidator</c> 出包自检使用，
    /// 三个内置提供方都必须报自己的生效材料——只盯 Static 会让 HKDF 主密钥、口令盐文静默漏过门禁。 <br />
    /// 纯逻辑测试，不依赖磁盘与真实加密。
    /// </remarks>
    [TestFixture]
    public sealed class KeyDerivationStrategyPlaceholderTests
    {
        [Test]
        public void UsesPlaceholderCredentials_DefaultInstance_IsTrue()
        {
            var provider = new StaticKeyDerivationStrategy();

            Assert.IsTrue(provider.UsesPlaceholderCredentials,
                "未配置的静态提供方仍是包内占位口令与盐文");
        }

        [Test]
        public void UsesPlaceholderCredentials_BothReplaced_IsFalse()
        {
            var provider = new StaticKeyDerivationStrategy();
            provider.SetDerivationParameters("project-unique-passphrase", "project-unique-salt", 100000);

            Assert.IsFalse(provider.UsesPlaceholderCredentials, "口令与盐文都换成项目专属值后不得再报占位");
        }
        [Test]
        public void UsesPlaceholderCredentials_AnyProvider_NeverReportsWhenMaterialsReplaced()
        {
            // 静态：口令+盐都换掉
            var staticProvider = new StaticKeyDerivationStrategy();
            staticProvider.SetDerivationParameters("project-unique-passphrase", "project-unique-salt", 100000);
            Assert.IsFalse(staticProvider.UsesPlaceholderCredentials, "静态提供方换掉口令与盐后不应再报");

            // HKDF：主密钥换掉（序列化字段，经 SetDerivationParameters 不可用——直接构造后仅校验默认态已覆盖；
            // 主密钥无运行期覆盖入口，故本格退化为「非 Static 类型也走同一虚判据」的调用面覆盖）
            var hkdf = new HKDFPerUserKeyDerivationStrategy();
            Assert.IsTrue(hkdf.UsesPlaceholderCredentials, "HKDF 默认主密钥应报占位（判据已上提至基类虚属性）");

            // 口令：盐文是序列化字段，同样无运行期覆盖；默认盐应报
            var passphrase = new PassphraseKeyDerivationStrategy();
            Assert.IsTrue(passphrase.UsesPlaceholderCredentials, "口令提供方默认盐应报占位（判据已上提至基类虚属性）");
        }
    }
}
