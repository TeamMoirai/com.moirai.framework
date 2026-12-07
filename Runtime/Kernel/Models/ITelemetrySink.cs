namespace Moirai.Atropos
{
    /// <summary>
    /// 必须上报事件类别（三类起步，扩展需同步更新文档）。
    /// </summary>
    public enum ETelemetryEventKind : byte
    {
        /// <summary>服务初始化失败（OnInit 抛出；<see cref="TelemetryEvent.ContractFullName"/> = 实现类型全名）。</summary>
        ServiceInitFailed = 0,

        /// <summary>服务异步关闭超预算（<see cref="TelemetryEvent.ContractFullName"/> = 实现类型全名；DetailCode 预留）。</summary>
        ServiceShutdownTimeout = 1,

        /// <summary>存档迁移结果（<see cref="TelemetryEvent.ContractFullName"/> = 域标识 <c>SaveService.Migration</c>；DetailCode = <see cref="Save.SaveError"/> 值，0 = 成功）。</summary>
        SaveMigrationResult = 2,
    }

    /// <summary>
    /// 结构化遥测事件（冷路径低频；只携带标识与数值，不带调用栈、不带自由文本）。
    /// </summary>
    public readonly struct TelemetryEvent
    {
        /// <summary>事件类别。</summary>
        public ETelemetryEventKind Kind { get; }

        /// <summary>事件主体标识（服务实现类型全名，或域级标识如 <c>SaveService.Migration</c>）。</summary>
        public string ContractFullName { get; }

        /// <summary>语义数值（按 <see cref="Kind"/> 解释：SaveError 值 / 预留码）。</summary>
        public int DetailCode { get; }

        /// <summary>事件 UTC 时间 ticks。</summary>
        public long UtcTicks { get; }

        /// <summary>
        /// 构造结构化事件。
        /// </summary>
        public TelemetryEvent(ETelemetryEventKind kind, string contractFullName, int detailCode, long utcTicks)
        {
            Kind = kind;
            ContractFullName = contractFullName;
            DetailCode = detailCode;
            UtcTicks = utcTicks;
        }
    }

    /// <summary>
    /// 可选上报通道契约：宿主注入（<see cref="GameServices.SetTelemetrySink"/>），框架只产生结构化事件，不绑定任何分析 SDK。
    /// </summary>
    /// <remarks>
    /// 未注册时上报调用为空操作，不影响 Release 性能； <br />
    /// 实现方约束：<see cref="Report"/> 不得抛出（容器就地隔离），不得阻塞（低频冷路径事件，实现内自行投递）；实现须线程安全（迁移结果事件可能来自工作线程）。
    /// </remarks>
    public interface ITelemetrySink
    {
        /// <summary>
        /// 上报一条结构化事件。
        /// </summary>
        void Report(in TelemetryEvent telemetryEvent);
    }
}
