using System;
using System.IO;
using System.Threading;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine;

namespace Service.Save
{
    /// <summary>
    /// 存档回归语料重建器：按当前写出管线生成 <see cref="SaveCorpusData"/> 版本目录下的全部样本。
    /// </summary>
    /// <remarks>显式执行，不进常规套件：重建等于改写历史样本，只在有意识换代语料时手动跑。</remarks>
    public class SaveCorpusGeneratorTests
    {
        private const ushort UNKNOWN_BACKEND = 9000;

        /// <summary>
        /// 只为产出"后端不在册"样本：写出时在册，回归时无人认领。
        /// </summary>
        private sealed class UnknownBackendSerializer : ISaveSerializer
        {
            public ushort BackendId => UNKNOWN_BACKEND;

            public byte[] Serialize<T>(T data)
            {
                return SaveSerializerRegistry.GetRequired(SaveBackendIds.JSON).Serialize(data);
            }

            public T Deserialize<T>(byte[] bytes)
            {
                return default;
            }
        }

        /// <summary>
        /// Emit_按当前写出管线重建语料
        /// </summary>
        [Explicit("语料是历史样本：重建等于改写历史，仅在确认线格式未变且有意识换代时手动执行")]
        [Test]
        public void Emit_RebuildsCorpusFromCurrentPipeline()
        {
            string directory = SaveCorpusData.CorpusDirectory;
            Directory.CreateDirectory(directory);
            string scratch = Path.Combine(Path.GetTempPath(), "moirai-save-corpus-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            string slot = Path.Combine(scratch, "slot.sav");
            try
            {
                WriteSlot(slot, new PlainSaveBackend(), isWithHistory: false);
                byte[] plainBytes = File.ReadAllBytes(slot);
                File.WriteAllBytes(Path.Combine(directory, "plain_json.sav"), plainBytes);

                using (UtfLogExpect.ScopedIgnore())
                {
                    EmitDamageSamples(directory, scratch, slot, plainBytes);
                }

                WriteSlot(slot, CreateEncryptedHandler(isCompressed: true), isWithHistory: false);
                byte[] compressedBytes = File.ReadAllBytes(slot);
                File.WriteAllBytes(Path.Combine(directory, "aes_gzip_json.sav"), compressedBytes);

                // 头部的压缩提供方 ID（偏移 24..27）不在任何校验覆盖内：改它即得"未来运行时写出的档"
                compressedBytes[24] = 200;
                compressedBytes[25] = 0;
                compressedBytes[26] = 0;
                compressedBytes[27] = 0;
                File.WriteAllBytes(Path.Combine(directory, "unknown_compression_id.sav"), compressedBytes);

                WriteSlot(slot, CreateEncryptedHandler(isCompressed: false), isWithHistory: true);
                File.Copy(slot, Path.Combine(directory, "aes_json_history.sav"), true);
            }
            finally
            {
                SaveSerializerRegistry.Unregister(UNKNOWN_BACKEND);
                if (Directory.Exists(scratch))
                {
                    Directory.Delete(scratch, true);
                }
            }

            Debug.Log($"[SaveCorpus] regenerated at {directory}");
        }

        private static void WriteSlot(string slot, SaveBackend handler, bool isWithHistory)
        {
            if (File.Exists(slot))
            {
                File.Delete(slot);
            }

            SavePaths paths = Paths(Path.GetDirectoryName(slot), slot);
            handler.SaveBlockCore(paths, "profile", SaveCorpusData.CreateProfile(), SaveBackendIds.JSON, 1, CancellationToken.None);
            if (isWithHistory)
            {
                handler.SaveBlockCore(paths, SaveServiceDefaults.META_BLOCK_KEY, SaveCorpusData.CreateMetadata(), SaveBackendIds.JSON, 1, CancellationToken.None);
            }
            else
            {
                handler.SaveBlockCore(paths, "options", SaveCorpusData.CreateOptions(), SaveBackendIds.JSON, 1, CancellationToken.None);
            }
        }

        private static SaveBackend CreateEncryptedHandler(bool isCompressed)
        {
            var provider = new StaticKeyDerivationStrategy();
            provider.SetDerivationParameters(SaveCorpusData.PASSPHRASE, SaveEncryptor.DEFAULT_SALT, SaveEncryptor.DEFAULT_ITERATIONS);
            var handler = new AESEncryptedSaveBackend { KeyProvider = provider };
            if (isCompressed)
            {
                handler.CompressionProvider = GZipCompressionStrategy.Shared;
            }

            return handler;
        }

        /// <summary>
        /// 损坏样本：截断头、单块位翻转、后端不在册。
        /// </summary>
        private static void EmitDamageSamples(string directory, string scratch, string slot, byte[] plainBytes)
        {
            byte[] truncated = new byte[16];
            Array.Copy(plainBytes, truncated, truncated.Length);
            File.WriteAllBytes(Path.Combine(directory, "truncated_header.sav"), truncated);

            string probePath = Path.Combine(scratch, "flip.sav");
            var handler = new PlainSaveBackend();
            SavePaths probePaths = Paths(scratch, probePath);
            // 自尾向头找"只坏 profile 块"的偏移：块数据区翻一位只伤及所在块，块表区翻一位会连坐整档；
            // 翻转后重算头 CRC——头校验放行，才轮得到逐块 CRC 这层隔离
            for (int offset = plainBytes.Length - 1; offset > 32; offset--)
            {
                byte[] candidate = (byte[])plainBytes.Clone();
                candidate[offset] ^= 0x01;
                PatchHeaderCrc(candidate);
                File.WriteAllBytes(probePath, candidate);
                SaveError optionsError = handler.TryLoadBlockCore<SaveCorpusData.Options>(probePaths, "options", out _);
                SaveError profileError = handler.TryLoadBlockCore<SaveCorpusData.Profile>(probePaths, "profile", out _);
                if (optionsError == SaveError.None && profileError == SaveError.Corrupted)
                {
                    File.WriteAllBytes(Path.Combine(directory, "block_bitflip.sav"), candidate);
                    break;
                }
            }

            Assert.IsTrue(File.Exists(Path.Combine(directory, "block_bitflip.sav")),
                "没找到只坏 profile 块的字节偏移：逐块 CRC 隔离层的样本无从产出");

            File.Delete(slot);
            SaveSerializerRegistry.Register(new UnknownBackendSerializer());
            var writer = new PlainSaveBackend();
            SavePaths paths = Paths(scratch, slot);
            writer.SaveBlockCore(paths, "options", SaveCorpusData.CreateOptions(), SaveBackendIds.JSON, 1, CancellationToken.None);
            writer.SaveBlockCore(paths, "profile", SaveCorpusData.CreateProfile(), UNKNOWN_BACKEND, 1, CancellationToken.None);
            File.Copy(slot, Path.Combine(directory, "unknown_backend_id.sav"), true);
        }

        /// <summary>
        /// 覆盖文件头载荷 CRC（offset 20-23）：头字段本身改动无需连带，载荷改动才要重算。
        /// </summary>
        private static void PatchHeaderCrc(byte[] fileBytes)
        {
            uint crc = Crc32.Compute(fileBytes.AsSpan(SaveFileHeader.Size));
            fileBytes[20] = (byte)crc;
            fileBytes[21] = (byte)(crc >> 8);
            fileBytes[22] = (byte)(crc >> 16);
            fileBytes[23] = (byte)(crc >> 24);
        }

        private static SavePaths Paths(string directory, string path)
        {
            return new SavePaths(directory, path, Path.GetFileNameWithoutExtension(path), "Corpus");
        }
    }
}
