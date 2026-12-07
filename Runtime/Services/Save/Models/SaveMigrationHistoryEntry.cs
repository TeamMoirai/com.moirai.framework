using System;
using System.Globalization;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 迁移历史条目结果。
    /// </summary>
    /// <remarks>迁移失败即中止且档不变（失败不落史），现仅成功结果。</remarks>
    public enum ESaveMigrationResult : byte
    {
        /// <summary>迁移步成功。</summary>
        Ok = 0,
    }

    /// <summary>
    /// 迁移历史条目（结构化审计：稳定迁移器 ID，不存类型全名）。
    /// </summary>
    public readonly struct SaveMigrationHistoryEntry
    {
        /// <summary>迁移步起始版本。</summary>
        public int FromVersion { get; }

        /// <summary>迁移步目标版本。</summary>
        public int ToVersion { get; }

        /// <summary>迁移器稳定 ID（显式声明或「起始>目标#优先级」兜底；旧格式记录为类型全名的不透明字符串）。</summary>
        public string MigratorId { get; }

        /// <summary>UTC 时间 ticks（0 = 旧格式记录时间不可解析）。</summary>
        public long UtcTicks { get; }

        /// <summary>迁移步结果。</summary>
        public ESaveMigrationResult Result { get; }

        /// <summary>
        /// 构造历史条目。
        /// </summary>
        public SaveMigrationHistoryEntry(int fromVersion, int toVersion, string migratorId, long utcTicks, ESaveMigrationResult result)
        {
            FromVersion = fromVersion;
            ToVersion = toVersion;
            MigratorId = migratorId;
            UtcTicks = utcTicks;
            Result = result;
        }
    }

    /// <summary>
    /// 迁移历史条目编解码（格式唯一真源）。
    /// </summary>
    /// <remarks>
    /// 新格式（4 段）<c>"{起始}->{目标}|{迁移器稳定 ID}|{UTC ticks}|{结果}"</c>（结果段现仅 <c>ok</c>）； <br />
    /// 旧格式（3 段）<c>"{起始}->{目标}|{迁移器类型全名}|{UTC ISO-8601}"</c> 兼容读取：ID 原样保留为不透明字符串、ISO 解析失败记 0、结果记 <c>Ok</c>（旧记录均为成功落史）； <br />
    /// 按段数区分新旧，两段式以外的畸形输入一律拒绝（返回 <c>false</c>，调用方按不透明字符串处理），旧记录永不回写改写。
    /// </remarks>
    public static class SaveMigrationHistory
    {
        /// <summary>结果段的成功标记。</summary>
        private const string OK_RESULT = "ok";

        /// <summary>版本边分隔符（<c>{起始}->{目标}</c>）。</summary>
        private const string VERSION_EDGE = "->";

        /// <summary>
        /// 格式化新格式历史条目（管理器写史唯一入口）。
        /// </summary>
        /// <param name="fromVersion">迁移步起始版本。</param>
        /// <param name="toVersion">迁移步目标版本。</param>
        /// <param name="migratorId">迁移器稳定 ID（非空）。</param>
        /// <param name="utcTicks">UTC 时间 ticks。</param>
        /// <param name="result">迁移步结果（现仅 <see cref="ESaveMigrationResult.Ok"/>）。</param>
        /// <returns>格式化条目。</returns>
        public static string FormatEntry(int fromVersion, int toVersion, string migratorId, long utcTicks, ESaveMigrationResult result)
        {
            if (migratorId == null)
            {
                throw new ArgumentNullException(nameof(migratorId));
            }

            if (result != ESaveMigrationResult.Ok)
            {
                throw new ArgumentOutOfRangeException(nameof(result), result, "Only Ok entries are persisted (failed migrations abort without writing history).");
            }

            return StringUtility.Format("{0}{1}{2}|{3}|{4}|{5}", fromVersion, VERSION_EDGE, toVersion, migratorId, utcTicks, OK_RESULT);
        }

        /// <summary>
        /// 解析历史条目（新旧格式自适应）。
        /// </summary>
        /// <param name="record">历史条目原文。</param>
        /// <param name="entry">解析结果（返回 <c>false</c> 时为 default）。</param>
        /// <returns>可解析返回 <c>true</c>。</returns>
        public static bool TryParseEntry(string record, out SaveMigrationHistoryEntry entry)
        {
            if (string.IsNullOrEmpty(record))
            {
                entry = default;
                return false;
            }

            string[] parts = record.Split('|');
            if (parts.Length != 3 && parts.Length != 4)
            {
                entry = default;
                return false;
            }

            int separator = parts[0].IndexOf(VERSION_EDGE, StringComparison.Ordinal);
            if (separator <= 0
                || !int.TryParse(parts[0].Substring(0, separator), NumberStyles.Integer, CultureInfo.InvariantCulture, out int fromVersion)
                || !int.TryParse(parts[0].Substring(separator + VERSION_EDGE.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int toVersion))
            {
                entry = default;
                return false;
            }

            long utcTicks;
            if (parts.Length == 4)
            {
                // 新格式：UTC ticks + 结果段（现仅 ok）
                if (!long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out utcTicks)
                    || parts[3] != OK_RESULT)
                {
                    entry = default;
                    return false;
                }
            }
            else
            {
                // 旧格式：UTC ISO-8601；ID 为类型全名不透明字符串，解析失败记 0
                if (DateTime.TryParse(parts[2], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime utc))
                {
                    utcTicks = utc.ToUniversalTime().Ticks;
                }
                else
                {
                    utcTicks = 0;
                }
            }

            entry = new SaveMigrationHistoryEntry(fromVersion, toVersion, parts[1], utcTicks, ESaveMigrationResult.Ok);
            return true;
        }
    }
}
