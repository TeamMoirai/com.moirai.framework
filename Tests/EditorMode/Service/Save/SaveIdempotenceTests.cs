using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 写幂等声明验收：内建本地后端声明幂等；接口契约存在且默认口径「未声明按不幂等」由类型系统决定。
    /// </summary>
    /// <remarks>
    /// 口径文档见 <c>Documentation~/IoResilience.md</c>；云镜像类后端按真实语义覆写为不幂等。
    /// </remarks>
    public class SaveIdempotenceTests
    {
        /// <summary>
        /// FileSaveStorageBackend_内建本地后端_声明写幂等
        /// </summary>
        [Test]
        public void FileSaveStorageBackend_BuiltInLocalBackend_DeclaresWriteIdempotent()
        {
            var backend = new FileSaveStorageBackend();

            Assert.IsTrue(backend is ISaveIdempotentCapability, "内建本地后端必须实现幂等声明接口");
            Assert.IsTrue(backend.IsWriteIdempotent,
                "本地写经原子替换/日志位中转，重复写入终态一致——声明幂等（IoResilience.md 口径）");
        }

        /// <summary>
        /// IsWriteIdempotent_虚属性_派生可覆写为不幂等
        /// </summary>
        [Test]
        public void IsWriteIdempotent_VirtualProperty_DerivedCanOverrideToNonIdempotent()
        {
            var backend = new NonIdempotentProbeBackend();

            Assert.IsFalse(backend.IsWriteIdempotent,
                "云镜像类后端可经虚属性覆写声明不幂等（重试器不得自动重放其写入）");
        }

        /// <summary>
        /// 覆写为不幂等的探针后端（模拟云镜像语义）。
        /// </summary>
        private sealed class NonIdempotentProbeBackend : FileSaveStorageBackend
        {
            public override bool IsWriteIdempotent => false;
        }
    }
}
