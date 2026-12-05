using System;
using Moirai.Atropos.Save;
using NUnit.Framework;

namespace Service.Save
{
    /// <summary>
    /// 迁移历史条目编解码验收（方案 W6.4）：新格式（稳定迁移器 ID + UTC ticks + 结果）round-trip；旧格式（类型全名 + ISO）兼容读取为不透明 ID；畸形输入拒绝。
    /// </summary>
    public class SaveMigrationHistoryTests
    {
        [Test]
        public void FormatEntry_NewFormat_WritesIdTicksAndOk()
        {
            string record = SaveMigrationHistory.FormatEntry(1, 2, "profile_1_2", 638776732800000000L, ESaveMigrationResult.Ok);
            Assert.AreEqual("1->2|profile_1_2|638776732800000000|ok", record, "新格式四段：版本边|稳定 ID|UTC ticks|结果");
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
        public void TryParseEntry_LegacyFormat_KeepsOpaqueIdAndParsesIso()
        {
            // 旧格式（W6.4 前）：迁移器类型全名 + UTC ISO-8601；ID 原样保留为不透明字符串，不回写改写
            bool parsed = SaveMigrationHistory.TryParseEntry("1->2|Moirai.Game.LegacyMigrator|2026-12-04T10:00:00.0000000Z", out SaveMigrationHistoryEntry entry);

            Assert.IsTrue(parsed);
            Assert.AreEqual(1, entry.FromVersion);
            Assert.AreEqual(2, entry.ToVersion);
            Assert.AreEqual("Moirai.Game.LegacyMigrator", entry.MigratorId);
            Assert.Greater(entry.UtcTicks, 0, "ISO 时间应解析为 UTC ticks");
            Assert.AreEqual(ESaveMigrationResult.Ok, entry.Result, "旧记录均为成功落史");
        }

        [Test]
        public void TryParseEntry_LegacyFormat_UnparseableTimestamp_TicksZero()
        {
            bool parsed = SaveMigrationHistory.TryParseEntry("1->2|Moirai.Game.LegacyMigrator|not-a-date", out SaveMigrationHistoryEntry entry);

            Assert.IsTrue(parsed, "旧格式时间不可解析仍保留条目（不透明读取）");
            Assert.AreEqual(0, entry.UtcTicks);
        }

        [Test]
        public void TryParseEntry_Malformed_ReturnsFalse()
        {
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry(null, out _), "null 拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("", out _), "空串拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("abc", out _), "无段结构拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("1->2|id", out _), "两段拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("1->2|id|123|ok|extra", out _), "五段拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("x->2|id|123|ok", out _), "起始版本非数字拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("1->|id|123|ok", out _), "目标版本缺失拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("1->2|id|x|ok", out _), "ticks 非数字拒绝");
            Assert.IsFalse(SaveMigrationHistory.TryParseEntry("1->2|id|123|failed", out _), "未知结果段拒绝（现仅 ok）");
        }
    }
}
