using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 门面能力契约编译期化验收：核心契约必实现面、可选能力协商（TryGetCapability）、内建 Handler 全能力声明。
    /// </summary>
    /// <remarks>
    /// 能力桩沙盒（IVT 放行面实现 internal 契约，业务测试桩不加 <c>[Serializable]</c>）； <br />
    /// 降级行为面（能力缺失时告警 + 跳过）由 Save 域既有管线回归兜底。
    /// </remarks>
    public class SaveServiceCapabilityTests
    {
        /// <summary>
        /// 仅实现核心契约的桩（模拟缺席可选能力的外部后端）。
        /// </summary>
        private class CoreOnlyBackendStub : ISaveBackend
        {
            SaveStorageBackend ISaveBackend.StorageBackend => null;
            UniTask ISaveBackend.UpsertRawBlocksAsync(SavePaths paths, List<SaveBlockEntry> additions, CancellationToken cancellationToken) => UniTask.CompletedTask;
            UniTask<Dictionary<string, byte[]>> ISaveBackend.ReadRawBlocksAsync(SavePaths paths, CancellationToken cancellationToken) => UniTask.FromResult<Dictionary<string, byte[]>>(new Dictionary<string, byte[]>());
            UniTask ISaveBackend.MergeRawBlocksAsync(SavePaths paths, List<SaveBlockEntry> additions, List<string> removals, Func<Dictionary<string, byte[]>, List<string>> removalResolver, CancellationToken cancellationToken) => UniTask.CompletedTask;
            bool ISaveBackend.TryGetSaveWriteTimeUtc(SavePaths paths, out DateTime writeTimeUtc)
            {
                writeTimeUtc = default;
                return false;
            }
        }

        /// <summary>
        /// 全能力桩（核心 + 两类可选能力）。
        /// </summary>
        private sealed class FullBackendStub : CoreOnlyBackendStub, ISaveBackendScreenshotCapability, ISaveBackendSyncBlockWriteCapability
        {
            UniTask ISaveBackendScreenshotCapability.WriteScreenshotAsync(SavePaths paths, byte[] pngBytes, CancellationToken cancellationToken) => UniTask.CompletedTask;
            void ISaveBackendSyncBlockWriteCapability.SaveBlock<T>(T data, string fileName, string key, string folderName, ushort backend, int dataVersion)
            {
            }
        }

        /// <summary>
        /// TryGetCapability_核心契约桩_协商成功
        /// </summary>
        [Test]
        public void TryGetCapability_CoreContractStub_NegotiatesSuccessfully()
        {
            bool available = SaveService.TryGetCapability(new CoreOnlyBackendStub(), out ISaveBackend capability);

            Assert.IsTrue(available, "实现核心契约的桩协商核心能力必须成功（编译期化主面）");
            Assert.IsNotNull(capability);
        }

        /// <summary>
        /// TryGetCapability_可选能力未实现_协商失败不抛
        /// </summary>
        [Test]
        public void TryGetCapability_OptionalCapabilityUnimplemented_NegotiationFailsWithoutThrow()
        {
            var stub = new CoreOnlyBackendStub();

            bool screenshot = SaveService.TryGetCapability(stub, out ISaveBackendScreenshotCapability screenshotCapability);
            bool syncWrite = SaveService.TryGetCapability(stub, out ISaveBackendSyncBlockWriteCapability syncWriteCapability);

            Assert.IsFalse(screenshot, "未实现截图能力的桩协商必须失败（降级口径，不抛异常）");
            Assert.IsNull(screenshotCapability);
            Assert.IsFalse(syncWrite, "未实现同步块写能力的桩协商必须失败");
            Assert.IsNull(syncWriteCapability);
        }

        /// <summary>
        /// TryGetCapability_全能力桩_两类可选能力协商成功
        /// </summary>
        [Test]
        public void TryGetCapability_FullCapabilityStub_BothOptionalCapabilitiesNegotiate()
        {
            var stub = new FullBackendStub();

            bool screenshot = SaveService.TryGetCapability(stub, out ISaveBackendScreenshotCapability _);
            bool syncWrite = SaveService.TryGetCapability(stub, out ISaveBackendSyncBlockWriteCapability _);

            Assert.IsTrue(screenshot);
            Assert.IsTrue(syncWrite);
        }

        /// <summary>
        /// 内建Handler_派生即全能力_三类契约全部实现
        /// </summary>
        [Test]
        public void BuiltInHandler_BaseDerivation_ImplementsAllThreeContracts()
        {
            Type[] interfaces = typeof(SaveBackend).GetInterfaces();

            Assert.IsTrue(Array.IndexOf(interfaces, typeof(ISaveBackend)) >= 0, "内建 Handler 必须实现核心能力契约");
            Assert.IsTrue(Array.IndexOf(interfaces, typeof(ISaveBackendScreenshotCapability)) >= 0, "内建 Handler 必须实现截图可选能力");
            Assert.IsTrue(Array.IndexOf(interfaces, typeof(ISaveBackendSyncBlockWriteCapability)) >= 0, "内建 Handler 必须实现同步块写可选能力");
        }
    }
}
