using System;
using System.Collections.Generic;

namespace Moirai.Atropos
{
    public static partial class GameServices
    {
        /// <summary>
        /// 服务诊断信息。供编辑器窗口和调试器组件展示已注册服务状态。
        /// </summary>
        internal struct DiagnosticInfo
        {
            public string ContractType;
            public string ImplementationType;
            public EServiceScopeKind Scope;
            public int Priority;
            public bool HasUpdate;
            public bool HasFixedUpdate;
            public bool HasLateUpdate;
            public bool HasGizmo;

            /// <summary>是否曾被熔断摘出某类轮询列表（Tick/FixedTick/LateTick 任一类别；历史事实，重新注册才复位）。</summary>
            public bool TrippedFromPoll;

            /// <summary>轮询耗时均值（毫秒；自上次 <see cref="ResetPollStatistics"/> 起累计），仅编辑器/开发构建非零。</summary>
            public float PollAvgMs;

            /// <summary>轮询耗时峰值（毫秒；统计窗口内单次最大值）。</summary>
            public float PollPeakMs;

            /// <summary>统计窗口内的轮询采样次数。</summary>
            public int PollSamples;

            /// <summary>Tick 类别连续失败计数（成功一次清零；Release 保留）。</summary>
            public int TickConsecutiveFailures;

            /// <summary>FixedTick 类别连续失败计数。</summary>
            public int FixedTickConsecutiveFailures;

            /// <summary>LateTick 类别连续失败计数。</summary>
            public int LateTickConsecutiveFailures;
        }

        /// <summary>
        /// 服务诊断快照（公开面，方案 W9.1.3）：冷路径只读投影，供调试面板与宿主上报。
        /// </summary>
        public struct ServiceDiagnostics
        {
            /// <summary>契约类型全名（一服务多契约时一行/契约）。</summary>
            public string ContractType;

            /// <summary>实现类型全名。</summary>
            public string ImplementationType;

            /// <summary>所在作用域。</summary>
            public EServiceScopeKind Scope;

            /// <summary>轮询优先级。</summary>
            public int Priority;

            /// <summary>是否具备 Tick 能力。</summary>
            public bool HasUpdate;

            /// <summary>是否具备 FixedTick 能力。</summary>
            public bool HasFixedUpdate;

            /// <summary>是否具备 LateTick 能力。</summary>
            public bool HasLateUpdate;

            /// <summary>是否具备 Gizmo 能力。</summary>
            public bool HasGizmo;

            /// <summary>是否曾被熔断摘出轮询列表（历史事实，重新注册才复位）。</summary>
            public bool TrippedFromPoll;

            /// <summary>Tick 类别连续失败计数（对应类别成功一次清零；Release 保留）。</summary>
            public int TickConsecutiveFailures;

            /// <summary>FixedTick 类别连续失败计数。</summary>
            public int FixedTickConsecutiveFailures;

            /// <summary>LateTick 类别连续失败计数。</summary>
            public int LateTickConsecutiveFailures;

            /// <summary>轮询耗时均值（毫秒；仅编辑器/开发构建非零）。</summary>
            public float PollAvgMs;

            /// <summary>轮询耗时峰值（毫秒）。</summary>
            public float PollPeakMs;

            /// <summary>轮询采样次数。</summary>
            public int PollSamples;
        }

        #region 诊断信息收集 [DIAGNOSTIC COLLECTION]

        /// <summary>
        /// 收集全部活跃作用域内已注册服务的诊断信息。
        /// </summary>
        internal static List<DiagnosticInfo> GetDiagnosticInfo()
        {
            var result = new List<DiagnosticInfo>();
            s_World?.CollectDiagnosticInfo(result);
            return result;
        }

        /// <summary>宿主上报通道（W9.1；启动期配置，未注册时上报为空操作）。</summary>
        private static ITelemetrySink s_TelemetrySink;

        /// <summary>
        /// 注册宿主上报通道（方案 W9.1；传 <c>null</c> 解除）。
        /// </summary>
        /// <remarks>冷路径配置项，启动期调用；实现须线程安全（迁移结果事件可能来自工作线程）且不抛出（容器就地隔离）。</remarks>
        public static void SetTelemetrySink(ITelemetrySink sink)
        {
            EnsureMainThread();
            s_TelemetrySink = sink;
        }

        /// <summary>
        /// 上报结构化遥测事件（方案 W9.1：未注册通道时空操作；sink 异常就地隔离，不影响业务管线）。
        /// </summary>
        /// <remarks>三类必须上报事件：服务初始化失败 / 服务关闭超预算 / 存档迁移结果。冷路径低频，无热路径成本。</remarks>
        internal static void ReportTelemetry(in TelemetryEvent telemetryEvent)
        {
            ITelemetrySink sink = s_TelemetrySink;
            if (sink == null)
            {
                return;
            }

            try
            {
                sink.Report(in telemetryEvent);
            }
            catch
            {
                // 上报通道故障不传播（W9.1：框架只产生事件，通道可用性由宿主自负）
            }
        }

        /// <summary>
        /// 服务诊断快照（方案 W9.1.3，公开冷路径）：供调试面板与宿主上报读取；每项含状态、连续失败计数、熔断标记与轮询耗时统计。
        /// </summary>
        /// <remarks>主线程调用；「在途操作数 / 最近错误码」为服务自报扩展位，随 W8.1 契约套件按服务补齐（现恒 0）。</remarks>
        public static IReadOnlyList<ServiceDiagnostics> GetDiagnosticsSnapshot()
        {
            EnsureMainThread();

            List<DiagnosticInfo> source = GetDiagnosticInfo();
            var snapshot = new ServiceDiagnostics[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                DiagnosticInfo info = source[i];
                snapshot[i] = new ServiceDiagnostics
                {
                    ContractType = info.ContractType,
                    ImplementationType = info.ImplementationType,
                    Scope = info.Scope,
                    Priority = info.Priority,
                    HasUpdate = info.HasUpdate,
                    HasFixedUpdate = info.HasFixedUpdate,
                    HasLateUpdate = info.HasLateUpdate,
                    HasGizmo = info.HasGizmo,
                    TrippedFromPoll = info.TrippedFromPoll,
                    TickConsecutiveFailures = info.TickConsecutiveFailures,
                    FixedTickConsecutiveFailures = info.FixedTickConsecutiveFailures,
                    LateTickConsecutiveFailures = info.LateTickConsecutiveFailures,
                    PollAvgMs = info.PollAvgMs,
                    PollPeakMs = info.PollPeakMs,
                    PollSamples = info.PollSamples,
                };
            }

            return snapshot;
        }

        /// <summary>
        /// 清零全部服务的轮询耗时统计（不影响失败计数与熔断状态）。用于诊断窗口切换观察时间窗。
        /// </summary>
        public static void ResetPollStatistics()
        {
            EnsureMainThread();
            s_World?.ResetPollStatistics();
        }

        #endregion
    }
}
