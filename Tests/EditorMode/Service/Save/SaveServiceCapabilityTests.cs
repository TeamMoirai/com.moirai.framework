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
        private class CoreOnlyBackendStub : ISaveServiceBackend
        {
            SaveStorageBackend ISaveServiceBackend.StorageBackend => null;
            UniTask ISaveServiceBackend.UpsertRawBlocksAsync(SavePaths paths, List<SaveBlockEntry> additions, CancellationToken cancellationToken) => UniTask.CompletedTask;
            UniTask<Dictionary<string, byte[]>> ISaveServiceBackend.ReadRawBlocksAsync(SavePaths paths, CancellationToken cancellationToken) => UniTask.FromResult<Dictionary<string, byte[]>>(new Dictionary<string, byte[]>());
            UniTask ISaveServiceBackend.MergeRawBlocksAsync(SavePaths paths, List<SaveBlockEntry> additions, List<string> removals, Func<Dictionary<string, byte[]>, List<string>> removalResolver, CancellationToken cancellationToken) => UniTask.CompletedTask;
            bool ISaveServiceBackend.TryGetSaveWriteTimeUtc(SavePaths paths, out DateTime writeTimeUtc)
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

        [Test]
        public void TryGetCapability_核心契约桩_协商成功()
        {
            bool available = SaveService.TryGetCapability(new CoreOnlyBackendStub(), out ISaveServiceBackend capability);

            Assert.IsTrue(available, "实现核心契约的桩协商核心能力必须成功（编译期化主面）");
            Assert.IsNotNull(capability);
        }

        [Test]
        public void TryGetCapability_可选能力未实现_协商失败不抛()
        {
            var stub = new CoreOnlyBackendStub();

            bool screenshot = SaveService.TryGetCapability(stub, out ISaveBackendScreenshotCapability screenshotCapability);
            bool syncWrite = SaveService.TryGetCapability(stub, out ISaveBackendSyncBlockWriteCapability syncWriteCapability);

            Assert.IsFalse(screenshot, "未实现截图能力的桩协商必须失败（降级口径，不抛异常）");
            Assert.IsNull(screenshotCapability);
            Assert.IsFalse(syncWrite, "未实现同步块写能力的桩协商必须失败");
            Assert.IsNull(syncWriteCapability);
        }

        [Test]
        public void TryGetCapability_全能力桩_两类可选能力协商成功()
        {
            var stub = new FullBackendStub();

            bool screenshot = SaveService.TryGetCapability(stub, out ISaveBackendScreenshotCapability _);
            bool syncWrite = SaveService.TryGetCapability(stub, out ISaveBackendSyncBlockWriteCapability _);

            Assert.IsTrue(screenshot);
            Assert.IsTrue(syncWrite);
        }

        [Test]
        public void 内建Handler_派生即全能力_三类契约全部实现()
        {
            Type[] interfaces = typeof(SaveServiceHandler).GetInterfaces();

            Assert.IsTrue(Array.IndexOf(interfaces, typeof(ISaveServiceBackend)) >= 0, "内建 Handler 必须实现核心能力契约");
            Assert.IsTrue(Array.IndexOf(interfaces, typeof(ISaveBackendScreenshotCapability)) >= 0, "内建 Handler 必须实现截图可选能力");
            Assert.IsTrue(Array.IndexOf(interfaces, typeof(ISaveBackendSyncBlockWriteCapability)) >= 0, "内建 Handler 必须实现同步块写可选能力");
        }
    }
}
