namespace Moirai.Atropos
{
    /// <summary>
    /// 框架内置服务轮询优先级常量：全部内置服务的 <see cref="IService.Priority"/> 统一压在 -1000 及以下，与业务服务（默认 0 及以上）分带。
    /// </summary>
    /// <remarks>
    /// 轮询按 Priority 降序（数值越大越先 Tick）。
    /// </remarks>
    public static class ServicePriorityOrder
    {
        /// <summary>GameObject 池服务（内置带最高，最先轮询）。</summary>
        public const int OBJECT_POOL = -1000;

        /// <summary>资源服务。</summary>
        public const int RESOURCE = -1002;

        /// <summary>中层内置服务默认优先级（音频/UI/计时器/场景/本地化/输入/配置表/存档）。</summary>
        /// <remarks>
        /// W8.5 审查结论：同值时轮询顺序<b>不保证</b>（<c>List.Sort</c> 不稳定，不得依赖注册序）； <br />
        /// 内置 MID_TIER 服务相互之间经方法面即时调用，无同帧 Tick 数据可见性依赖，故维持同值； <br />
        /// 业务侧若与内置服务（或彼此）存在同帧可见性依赖，必须设置显式差值（建议 ≥100），并经探针测试钉住顺序。
        /// </remarks>
        public const int MID_TIER = -1005;

        /// <summary>调试器服务。</summary>
        public const int DEBUGGER = -1009;

        /// <summary>流程服务（内置带最低，最后轮询）。</summary>
        public const int PROCEDURE = -1010;
    }
}
