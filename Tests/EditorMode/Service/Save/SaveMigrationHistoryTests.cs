using System;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 迁移历史条目编解码验收：格式（稳定迁移器 ID + UTC ticks + 结果）round-trip；非格式输入拒绝。
    /// </summary>
    public class SaveMigrationHistoryTests
    {
        [Test]
        public void FormatEntry_NewFormat_WritesIdTicksAndOk()
        {
            string record = SaveMigrationHistory.FormatEntry(1, 2, "profile_1_2", 638776732800000000L, ESaveMigrationResult.Ok);
            Assert.AreEqual("1->2|profile_1_2|638776732800000000|ok", record, "四段格式：版本边|稳定 ID|UTC ticks|结果");
        }

        [Test]
        public void FormatEntry_NullId_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => SaveMigrationHistory.FormatEntry(1, 2, null, 0, ESaveMigrationResult.Ok));
        }

        [Test]
        public void TryParseEntry_NewFormat_RoundTrips()
        {
            bool parsed = SaveMigrationHistory.TryParseEntry("1->2|profile_1_2|638776732800000000|ok", out SaveMigrationHistoryEntry entry);

            Assert.IsTrue(parsed);
            Assert.AreEqual(1, entry.FromVersion);
            Assert.AreEqual(2, entry.ToVersion);
            Assert.AreEqual("profile_1_2", entry.MigratorId);
            Assert.AreEqual(638776732800000000L, entry.UtcTicks);
            Assert.AreEqual(ESaveMigrationResult.Ok, entry.Result);
        }

        [Test]
        public void TryParseEntry_Malformed_ReturnsFalse()
        {
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry(null, out _), "null 拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("", out _), "空串拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("abc", out _), "无段结构拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("1->2|id", out _), "两段拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("1->2|Moirai.Game.LegacyMigrator|2026-12-04T10:00:00Z", out _), "三段历史格式拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("1->2|id|123|ok|extra", out _), "五段拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("x->2|id|123|ok", out _), "起始版本非数字拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("1->|id|123|ok", out _), "目标版本缺失拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("1->2|id|x|ok", out _), "ticks 非数字拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("1->2|id|123|failed", out _), "未知结果段拒绝（现仅 ok）");
        }
    }
}
