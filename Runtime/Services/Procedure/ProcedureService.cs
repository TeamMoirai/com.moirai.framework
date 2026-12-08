using System;
using System.Collections.Generic;
using Moirai.Atropos.Debugger;
using Moirai.Atropos.Localization;
using Moirai.Atropos.Asset;
using Moirai.Atropos.Timer;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Procedure
{
    /// <summary>
    /// 流程服务外观（Facade）；流程状态机后端经 <see cref="ProcedureServiceSettings"/> 选择。
    /// </summary>
    /// <remarks>
    /// 依赖组合：世界初始化按 <c>[ServiceDependency]</c> 声明拓扑排序，缺失/循环 fail-fast；调试面板注册要求 <see cref="DebuggerService"/> 拓扑先行。<br />
    /// 处理器懒加载：优先经 <c>GetHandlerFromSettings</c> 从 <see cref="ProcedureServiceSettings"/> 解析，未配置回退 <br />
    /// <see cref="CreateDefaultHandler"/>。<br />
    /// <see cref="Handler"/> 由 <c>ProviderHandlerHostGenerator</c> 生成（线程安全懒加载）。<br />
    /// 时序门槛：<see cref="AssetService"/> / UI 服务 / <see cref="LocalizationService"/> / <see cref="TimerService"/> <br />
    /// 须在流程 OnInit 前就绪（非本服务自身消费，极简项目应移除对应声明）。<br />
    /// 未就绪降级：查询类 API 返回安全默认值；<see cref="StartProcedure"/> / <see cref="ChangeState"/> 忽略并告警； <br />
    /// <see cref="Initialize"/> / <see cref="RestartProcedure"/> 仅要求处理器在位，后端直接调用 fail-fast。<br />
    /// 切换广播：<see cref="onProcedureChanged"/> 在切换完成后同步触发，回调异常逐订阅者隔离；回调内禁止同步切换（重入抛 <see cref="GameException"/>）， <br />
    /// OnEnter/OnLeave 内合法嵌套不受影响。
    /// </remarks>
    [ProviderHandlerHost(typeof(IProcedureService), typeof(DefaultProcedureBackend))]
    public static partial class ProcedureService
    {
        private static readonly ProcedureBase[] s_EmptyProcedures = new ProcedureBase[0];
        private static readonly ProcedureTransitionRecord[] s_EmptyTransitions = new ProcedureTransitionRecord[0];


#if UNITY_EDITOR
        /// <summary>
        /// 重置静态状态：兼容关闭 Domain Reload 的编辑器工作流（进入 Play 时清空上一会话残留）。
        /// </summary>
        /// <remarks>关掉域重载后静态位不再自动复位：告警闸门归零、切换广播摘掉上一会话的订阅者，其余静态位由懒加载/认领路径每会话重建。</remarks>
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            onProcedureChanged = null;
        }
#endif

        #region 生命周期 [LIFECYCLE]

        /// <summary>
        /// 从 <see cref="ProcedureServiceSettings"/> 解析流程处理器。
        /// </summary>
        /// <remarks>
        /// 由生成的懒装配链调用（预热在入图期、懒加载在世界就绪后）；解析出的实例经容器登记契约绑定。 <br />
        /// 懒加载主路径下 settings 已配置时 <see cref="CreateDefaultHandler"/> 被短路。
        /// </remarks>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static IProcedureService GetHandlerFromSettings()
        {
            return ProcedureServiceSettings.ProcedureServiceHandler;
        }

        /// <summary>
        /// 容器编排（后端 OnInit 经 Manager 钩子调用）：注册调试面板。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void OnHandlerInitialized(IDebuggerService debugger)
        {
            debugger.RegisterDebuggerWindow("Profiler/Procedure", new ProcedureServiceDebuggerWindow());
        }

        /// <summary>
        /// 容器收尾（后端 OnShutdown 经 Manager 钩子调用）：注销调试面板。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void OnHandlerShuttingDown(IDebuggerService debugger)
        {
            debugger?.UnregisterDebuggerWindow("Profiler/Procedure");
        }
        #endregion

        #region 属性 [PROPERTIES]

        /// <summary>状态机是否已就绪（处理器在位且已 <see cref="Initialize"/>）。</summary>
        /// <remarks>
        /// 直接调用处理器时须先经此守卫——外观查询/变更已内建降级，后端路径仍会 fail-fast。
        /// </remarks>
        public static bool IsStateReady => Internal_PeekHandler()?.IsStateReady ?? false;

        /// <summary>当前流程（处理器缺失或状态机未就绪时为 null）。</summary>
        public static ProcedureBase CurrentProcedure =>
            Internal_PeekHandler() != null && Internal_PeekHandler().IsStateReady ? Internal_PeekHandler().CurrentProcedure : null;

        /// <summary>当前流程持续时间（处理器缺失或状态机未就绪时为 0）。</summary>
        public static float CurrentProcedureTime =>
            Internal_PeekHandler() != null && Internal_PeekHandler().IsStateReady ? Internal_PeekHandler().CurrentProcedureTime : 0f;

        /// <summary>已注册的全部流程（未就绪时为空集）。</summary>
        public static IReadOnlyCollection<ProcedureBase> Procedures => Internal_PeekHandler()?.Procedures ?? s_EmptyProcedures;

        /// <summary>最近的流程切换历史（时间升序；未就绪时为空集）。</summary>
        public static IReadOnlyList<ProcedureTransitionRecord> TransitionHistory =>
            Internal_PeekHandler()?.TransitionHistory ?? s_EmptyTransitions;

        /// <summary>流程切换广播：在切换完成（新流程 OnEnter 返回）后同步触发；启动切换 From 为 null。</summary>
        /// <remarks>
        /// 关停切换不广播（仅记入 <see cref="TransitionHistory"/>）；回调异常被逐订阅者隔离，不中断状态机。 <br />
        /// 回调内禁止同步 <see cref="StartProcedure"/> / <see cref="ChangeState"/>（会抛 <see cref="GameException"/>）。
        /// </remarks>
        public static event Action<ProcedureTransitionRecord> onProcedureChanged;

        /// <summary>
        /// 由 <see cref="ProcedureServiceHandler.RecordTransition"/> 调用的内部广播入口——逐订阅者隔离异常。
        /// </summary>
        internal static void Internal_RaiseProcedureChanged(in ProcedureTransitionRecord record)
        {
            var handlers = onProcedureChanged;
            if (handlers == null)
            {
                return;
            }

            foreach (Action<ProcedureTransitionRecord> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(record);
                }
                catch (Exception ex)
                {
                    LogUtility.Error(StringUtility.Format("ProcedureChanged subscriber '{0}' threw: {1}",
                        handler.Method.DeclaringType?.FullName, ex));
                }
            }
        }

        #endregion

        #region 流程管理 [PROCEDURE MANAGEMENT]

        /// <summary>
        /// 初始化流程管理器（处理器缺失时忽略并告警；不要求状态机已就绪——本 API 即引导入口）。
        /// </summary>
        /// <param name="procedures">流程管理器包含的流程。</param>
        public static void Initialize(params ProcedureBase[] procedures)
        {
            if (TryGetHandler("Initialize", out var handler))
            {
                handler.Initialize(procedures);
            }
        }

        /// <summary>
        /// 开始流程（未就绪时忽略并告警）。
        /// </summary>
        /// <typeparam name="T">要开始的流程类型。</typeparam>
        public static void StartProcedure<T>() where T : ProcedureBase
        {
            if (TryGetReadyHandler("StartProcedure", out var handler))
            {
                handler.StartProcedure(typeof(T));
            }
        }

        /// <summary>
        /// 开始流程（未就绪时忽略并告警）。
        /// </summary>
        /// <param name="procedureType">要开始的流程类型。</param>
        public static void StartProcedure(Type procedureType)
        {
            if (TryGetReadyHandler("StartProcedure", out var handler))
            {
                handler.StartProcedure(procedureType);
            }
        }

        /// <summary>
        /// 是否存在流程（处理器缺失或状态机未就绪时为 false）。
        /// </summary>
        /// <typeparam name="T">要检查的流程类型。</typeparam>
        /// <returns>是否存在流程。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool HasProcedure<T>() where T : ProcedureBase =>
            Internal_PeekHandler() != null && Internal_PeekHandler().IsStateReady && Internal_PeekHandler().HasProcedure(typeof(T));

        /// <summary>
        /// 是否存在流程（处理器缺失或状态机未就绪时为 false）。
        /// </summary>
        /// <param name="procedureType">要检查的流程类型。</param>
        /// <returns>是否存在流程。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool HasProcedure(Type procedureType) =>
            Internal_PeekHandler() != null && Internal_PeekHandler().IsStateReady && Internal_PeekHandler().HasProcedure(procedureType);

        /// <summary>
        /// 切换流程（未就绪时忽略并告警）。
        /// </summary>
        /// <typeparam name="T">要切换的流程类型。</typeparam>
        public static void ChangeState<T>() where T : ProcedureBase
        {
            if (TryGetReadyHandler("ChangeState", out var handler))
            {
                handler.ChangeState(typeof(T));
            }
        }

        /// <summary>
        /// 切换流程（未就绪时忽略并告警）。
        /// </summary>
        /// <param name="procedureType">要切换的状态类型。</param>
        public static void ChangeState(Type procedureType)
        {
            if (TryGetReadyHandler("ChangeState", out var handler))
            {
                handler.ChangeState(procedureType);
            }
        }

        /// <summary>
        /// 获取流程（处理器缺失或状态机未就绪时为 null）。
        /// </summary>
        /// <typeparam name="T">要获取的流程类型。</typeparam>
        /// <returns>要获取的流程。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ProcedureBase GetProcedure<T>() where T : ProcedureBase =>
            Internal_PeekHandler() != null && Internal_PeekHandler().IsStateReady ? Internal_PeekHandler().GetProcedure(typeof(T)) : null;

        /// <summary>
        /// 获取流程（处理器缺失或状态机未就绪时为 null）。
        /// </summary>
        /// <param name="procedureType">要获取的流程类型。</param>
        /// <returns>要获取的流程。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ProcedureBase GetProcedure(Type procedureType) =>
            Internal_PeekHandler() != null && Internal_PeekHandler().IsStateReady ? Internal_PeekHandler().GetProcedure(procedureType) : null;

        /// <summary>
        /// 重启流程。默认使用第一个流程作为启动流程（处理器缺失时忽略并告警；不要求状态机已就绪）。
        /// </summary>
        /// <param name="procedures">新的流程。</param>
        /// <returns>是否重启成功。</returns>
        public static bool RestartProcedure(params ProcedureBase[] procedures)
        {
            if (!TryGetHandler("RestartProcedure", out var handler))
            {
                return false;
            }

            return handler.RestartProcedure(procedures);
        }

        #endregion

        #region 就绪诊断 [READINESS DIAGNOSTICS]

        /// <summary>
        /// 获取处理器；缺失时告警（引导时序错误须在控制台显式暴露，而非静默丢调用）。
        /// </summary>
        private static bool TryGetHandler(string apiName, out IProcedureService handler)
        {
            handler = Internal_PeekHandler();
            if (handler != null)
            {
                return true;
            }

            LogUtility.Warning(StringUtility.Format(
                "ProcedureService.{0} 被调用时流程服务未就绪（世界未初始化或已关闭），调用已忽略。", apiName));
            return false;
        }

        /// <summary>
        /// 获取已就绪的处理器（已 <see cref="Initialize"/>）；处理器缺失或状态机未初始化时告警并返回 false。
        /// </summary>
        /// <remarks>
        /// <see cref="Initialize"/> / <see cref="RestartProcedure"/> 不走本守卫——二者是引导/重建入口。
        /// </remarks>
        private static bool TryGetReadyHandler(string apiName, out IProcedureService handler)
        {
            if (!TryGetHandler(apiName, out handler))
            {
                return false;
            }

            if (!handler.IsStateReady)
            {
                LogUtility.Warning(StringUtility.Format(
                    "ProcedureService.{0} 被调用时状态机未初始化（需先 Initialize），调用已忽略。", apiName));
                return false;
            }

            return true;
        }

        #endregion
    }
}
