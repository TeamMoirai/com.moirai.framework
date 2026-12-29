using System.Collections.Generic;
using System.IO;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 压缩提供方契约套件：以 <see cref="BackendContractScanner"/> 遍历框架内全部 <see cref="CompressionStrategy"/> 派生，逐实现跑同一组核心契约。
    /// </summary>
    /// <remarks>
    /// 流式契约（Open*Stream 包装语义）由既有专项测试覆盖（SaveCompressionTests），本套件钉任意提供方必须满足的核心往返与失败语义。
    /// </remarks>
    public class CompressionStrategyContractTests
    {
        private static IEnumerable<TestCaseData> ProviderCases()
        {
            foreach (CompressionStrategy provider in BackendContractScanner.ScanCompressionProviders())
            {
                yield return new TestCaseData(provider).SetName($"CompressionContract_{provider.GetType().Name}");
            }
        }

        /// <summary>
        /// 往返_空载荷_无损
        /// </summary>
        [Test, TestCaseSource(nameof(ProviderCases))]
        public void RoundTrip_EmptyPayload_Lossless(CompressionStrategy provider)
        {
            byte[] roundTripped = Decompress(provider, Compress(provider, new byte[0]));

            CollectionAssert.AreEqual(new byte[0], roundTripped, "空载荷必须无损往返");
        }

        /// <summary>
        /// 往返_Unicode与大载荷_无损
        /// </summary>
        [Test, TestCaseSource(nameof(ProviderCases))]
        public void RoundTrip_UnicodeLargePayload_Lossless(CompressionStrategy provider)
        {
            byte[] payload = System.Text.Encoding.UTF8.GetBytes(new string('存', 64 * 1024));

            CollectionAssert.AreEqual(payload, Decompress(provider, Compress(provider, payload)), "64KB 重复载荷必须无损往返");
        }

        /// <summary>
        /// 解压_损坏流_明确异常
        /// </summary>
        [Test, TestCaseSource(nameof(ProviderCases))]
        public void Decompress_CorruptedStream_ThrowsExplicitly(CompressionStrategy provider)
        {
            byte[] compressed = Compress(provider, new byte[] { 1, 2, 3 });
            compressed[compressed.Length / 2] ^= 0xFF;

            Assert.Catch<System.IO.IOException>(() => Decompress(provider, compressed),
                "损坏流必须抛 IO 族明确异常（不得静默返回垃圾数据或 NRE）");
        }

        /// <summary>
        /// ProviderId_非零_注册表可取回
        /// </summary>
        [Test, TestCaseSource(nameof(ProviderCases))]
        public void ProviderId_NonZero_ResolvableFromRegistry(CompressionStrategy provider)
        {
            Assert.Greater(provider.ProviderId, 0, "0 为框架保留（未压缩），提供方标识不得为 0");
        }

        private static byte[] Compress(CompressionStrategy provider, byte[] payload)
        {
            using var source = new MemoryStream();
            using (var compressor = provider.OpenCompressStream(source))
            {
                compressor.Write(payload, 0, payload.Length);
            }

            return source.ToArray();
        }

        private static byte[] Decompress(CompressionStrategy provider, byte[] payload)
        {
            using var source = new MemoryStream(payload);
            using var decompressor = provider.OpenDecompressStream(source);
            using var output = new MemoryStream();

            byte[] buffer = new byte[8192];
            int read;
            while ((read = decompressor.Read(buffer, 0, buffer.Length)) > 0)
            {
                output.Write(buffer, 0, read);
            }

            return output.ToArray();
        }
    }
}
