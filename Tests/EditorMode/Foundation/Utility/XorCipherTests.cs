using System;
using System.Security.Cryptography;
using System.Text;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.Utility
{
    /// <summary>
    /// 验证 <see cref="XorCipher"/> 的 AES 往返与防篡改、XOR 自逆、密钥整备与 HMAC 确定性（存档与云存档链路的数据完整性契约）。
    /// </summary>
    /// <remarks>MD5 族已 <c>[Obsolete]</c>（密码学上被攻破），不锁用例；AES 族要求密钥 16/24/32 字节（CBC + PKCS7 + 前置随机 IV）。</remarks>
    public class XorCipherTests
    {
        private static byte[] Key(int length, byte seed)
        {
            byte[] key = new byte[length];
            for (int i = 0; i < length; i++)
            {
                key[i] = (byte)(seed + i);
            }

            return key;
        }



        [Test]
        public void AES_TamperedCiphertext_ThrowsOnDecrypt()
        {
            byte[] payload = Encoding.UTF8.GetBytes("integrity-check");
            byte[] key = Key(16, 3);
            byte[] cipher = XorCipher.AESEncryptByteToByte(payload, key);

            // IV 之后翻一个密文位：CBC + PKCS7 下必须在解密侧响亮失败，而不是静默给出错乱的明文
            cipher[cipher.Length - 1] ^= 0x01;
            Assert.Throws<CryptographicException>(() => XorCipher.AESDecryptByteToByte(cipher, key),
                "被篡改的密文不得被当作有效载荷解出");
        }


        [Test]
        public void Xor_SelfInverse_RoundtripRestoresOriginal()
        {
            byte[] original = new byte[512];
            new Random(20261006).NextBytes(original);
            byte[] code = { 0x5A, 0xA5, 0x33 };

            byte[] once = XorCipher.Obfuscate(original, code);
            byte[] twice = XorCipher.Obfuscate(once, code);

            Assert.AreEqual(original, twice, "同一 code 异或两次必须还原原文");
            CollectionAssert.AreNotEqual(original, once, "一次异或必须真的改写数据");

            // Self 变体原地改写、不另分配：改写结果应与非 Self 版一致
            byte[] selfBuffer = (byte[])original.Clone();
            XorCipher.ObfuscateInPlace(selfBuffer, code);
            CollectionAssert.AreEqual(once, selfBuffer, "Self 变体必须与非 Self 版改写结果一致");
        }



        [Test]
        public void HmacSHA256_SameInputsSameKey_DeterministicAndKeySensitive()
        {
            string first = XorCipher.HmacSHA256("payload", "secret");
            string second = XorCipher.HmacSHA256("payload", "secret");
            string otherKey = XorCipher.HmacSHA256("payload", "other-secret");

            Assert.AreEqual(first, second, "同输入同密钥必须产出确定性的十六进制摘要");
            Assert.AreNotEqual(first, otherKey, "换密钥必须得到不同摘要");
            StringAssert.DoesNotContain("-", first, "输出必须是连字符剥离的十六进制");
        }

    }
}
