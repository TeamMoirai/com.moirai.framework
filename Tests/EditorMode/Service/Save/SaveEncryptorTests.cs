using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// <see cref="SaveEncryptor"/>（AES-CBC + 随机 IV + HMAC-SHA256 + PBKDF2-SHA256）行为与安全语义测试。
    /// </summary>
    public class SaveEncryptorTests
    {
        private SaveEncryptor _encryptor;

        [SetUp]
        public void SetUp()
        {
            _encryptor = new SaveEncryptor
            {
                // 测试专用低迭代次数加速派生；派生强度由 DefaultIterations 契约测试锁定
                Iterations = 1000
            };
        }
        [TestCase(0)]
        [TestCase(16)]
        [TestCase(65536)]
        public void RoundTrip_PreservesPayload(int size)
        {
            var payload = new byte[size];
            var random = new Random(20260906);
            random.NextBytes(payload);

            var encrypted = new MemoryStream();
            using (var input = new MemoryStream(payload))
            {
                _encryptor.Encrypt(input, encrypted, "key-a");
            }

            // 载荷布局 [16B IV][密文][32B MAC]——空明文也含填充块
            Assert.GreaterOrEqual(encrypted.Length, 16 + 16 + 32, "密文应至少包含 IV、一个 AES 块与 HMAC 摘要");
            if (size > 0)
            {
                CollectionAssert.AreNotEqual(payload, encrypted.ToArray(), "密文不应等于明文");
            }

            var decrypted = new MemoryStream();
            encrypted.Position = 0;
            _encryptor.Decrypt(encrypted, decrypted, "key-a");

            CollectionAssert.AreEqual(payload, decrypted.ToArray(), $"解密应还原 {size} 字节明文");
        }
        [Test]
        public void TamperedCiphertext_ThrowsCryptographicException()
        {
            // 位翻转篡改（含非末块位置）必须被 HMAC 拦截——CBC-only 旧格式对此不可检测
            var payload = new byte[64];
            new Random(2).NextBytes(payload);

            var cipher = EncryptToBytes(payload, "key-a");
            cipher[20] ^= 0xFF;

            var decrypted = new MemoryStream();
            using (var input = new MemoryStream(cipher))
            {
                Assert.Throws<CryptographicException>(
                    () => _encryptor.Decrypt(input, decrypted, "key-a"),
                    "密文中段篡改应被 HMAC 校验拦截");
            }
        }
        private byte[] Encrypt(byte[] payload, string key, string salt)
        {
            _encryptor.Salt = salt;
            var output = new MemoryStream();
            using (var input = new MemoryStream(payload))
            {
                _encryptor.Encrypt(input, output, key);
            }

            return output.ToArray();
        }

        private byte[] EncryptToBytes(byte[] payload, string key)
        {
            return Encrypt(payload, key, _encryptor.Salt);
        }
    }
}
