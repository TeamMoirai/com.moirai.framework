using System;
using System.Collections.Generic;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 存档槽位元数据（持久化于保留块 <c>__meta</c>，JSON 后端）。
    /// </summary>
    /// <remarks>
    /// 扩展字段走 <see cref="Custom"/> 字典，供存档列表 UI 展示版本与自定义信息。
    /// </remarks>
    [Serializable]
    public sealed class SaveMetadata
    {
        /// <summary>游戏版本号（写入时的 <c>Application.version</c> 由调用方填入）。</summary>
        public string GameVersion;

        /// <summary>存档数据版本（迁移总线判定基准，int 递增）。</summary>
        /// <remarks>
        /// 版本化激活（<c>SaveMigrationManager.CurrentVersion &gt; 0</c>）时由框架在写盘管线盖章为当前版本；无元数据块或缺省该字段的旧档按版本 0 处理。游戏层不应手动赋值。
        /// </remarks>
        public int SaveVersion;

        /// <summary>迁移历史审计（迁移总线追加，每条记录一次迁移步）。</summary>
        /// <remarks>
        /// 新格式（W6.4）<c>"{起始版本}->{目标版本}|{迁移器稳定 ID}|{UTC ticks}|{结果}"</c>（结果段现仅 <c>ok</c>）；随迁移回写持久化，游戏层只读使用。 <br />
        /// 旧格式 <c>"{起始版本}->{目标版本}|{迁移器类型名}|{UTC 时间 ISO-8601}"</c> 的既有记录原样保留、作为不透明字符串读取且不回写改写。 <br />
        /// 解析经 <see cref="SaveMigrationHistory.TryParseEntry"/>（按段数区分新旧格式）。
        /// </remarks>
        public List<string> MigrationHistory;

        /// <summary>截图缩略图文件名（sidecar <c>.screenshot.png</c>，与存档文件同目录；<c>null</c> = 无截图）。</summary>
        /// <remarks>
        /// 由截图管线（<c>SaveService.CaptureScreenshotAsync</c>）镜像写入，游戏层只读使用。
        /// </remarks>
        public string ThumbnailFileName;

        /// <summary>游玩时长（<see cref="TimeSpan"/> ticks；0 = 未记录）。</summary>
        /// <remarks>
        /// 游戏层按自身累计口径填充，框架不假定跨会话累计语义；存档列表 UI 展示用。
        /// </remarks>
        public long PlayTimeTicks;

        /// <summary>保存时活动场景名（<c>null</c> = 未记录）。</summary>
        /// <remarks>
        /// 截图管线镜像时自动填充当前活动场景；游戏层也可经 <c>SaveMetadataAsync</c> 自行写入。
        /// </remarks>
        public string SceneName;

        /// <summary>自定义扩展键值（关卡名、难度标识等由游戏层自行约定）。</summary>
        public Dictionary<string, string> Custom;
    }
}
