namespace Moirai.Atropos.Procedure
{
    /// <summary>
    /// 流程服务注册描述符；用户面经 <see cref="GameApp.Procedure"/> 访问。切换广播由后端实例事件承载。
    /// </summary>
    [ProviderHandlerHost(typeof(IProcedureService), typeof(DefaultProcedureBackend))]
    internal static partial class ProcedureService
    {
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
    }
}
