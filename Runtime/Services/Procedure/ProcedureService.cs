using System;
using Moirai.Atropos.Localization;

namespace Moirai.Atropos.Procedure
{
    /// <summary>
    /// 流程服务注册描述符与切换广播宿主；用户面经 <see cref="GameApp.Procedure"/> 访问。
    /// </summary>
    [ProviderHandlerHost(typeof(IProcedureService), typeof(DefaultProcedureBackend))]
    internal static partial class ProcedureService
    {
#if UNITY_EDITOR
        /// <summary>
        /// 重置静态状态：兼容关闭 Domain Reload 的编辑器工作流（进入 Play 时清空上一会话残留）。
        /// </summary>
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
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static IProcedureService GetHandlerFromSettings()
        {
            return ProcedureServiceSettings.ProcedureServiceHandler;
        }

        #endregion

        #region 事件 [EVENTS]

        /// <summary>流程切换广播：在切换完成（新流程 OnEnter 返回）后同步触发；启动切换 From 为 null。</summary>
        public static event Action<ProcedureTransitionRecord> onProcedureChanged;

        /// <summary>
        /// 由 <see cref="ProcedureBackendPolicy.RecordTransition"/> 调用的内部广播入口——逐订阅者隔离异常。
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
    }
}
