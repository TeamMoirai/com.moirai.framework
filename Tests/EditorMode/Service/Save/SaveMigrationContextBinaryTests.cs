using System.Collections.Generic;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 迁移上下文二进制块字段级操作验收（方案 W6.5）：不再告警跳过，记迁移失败并中止（整块转换走 TransformBlock）。
    /// </summary>
    public class SaveMigrationContextBinaryTests
    {
        [Test]
        public void FieldOp_OnBinaryBlock_RecordsMigrationFailure()
        {
            var blocks = new List<SaveBlockEntry>
            {
                new SaveBlockEntry("bin", 1, SaveBackendIds.MESSAGE_PACK, new byte[] { 0x01 }),
            };
            var context = new SaveMigrationContext(blocks, 1, 2, "slot", "folder");

            bool hit = context.RenameField("bin", "a", "b");

            Assert.IsFalse(hit, "二进制块字段级操作不得命中（不支持）");
            Assert.IsNotNull(context.ErrorDetail, "W6.5：必须记迁移失败（不再告警跳过）");
            StringAssert.Contains("TransformBlock", context.ErrorDetail, "失败明细应引导整块转换正路");
        }

        [Test]
        public void FieldOp_OnMissingBlock_IsNoOp()
        {
            var context = new SaveMigrationContext(new List<SaveBlockEntry>(), 1, 2, "slot", "folder");

            Assert.IsFalse(context.RenameField("absent", "a", "b"), "块不存在为无操作");
            Assert.IsNull(context.ErrorDetail, "无操作不记失败");
        }
    }
}
