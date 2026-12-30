namespace Moirai.Atropos.Timer
{
    /// <summary>
    /// 计时器服务注册描述符：仅保留 settings 解析与容器预热所需的装配入口，用户面经 <see cref="GameApp.Timer"/> 访问。
    /// </summary>
    /// <remarks>
    /// 默认后端 <see cref="DefaultTimerBackend"/> 是时间轮（<c>Delay</c> 系列）与帧计时（<c>WaitFrame</c> 系列）两条泳道的复合外观， <br />
    /// 可在 <see cref="TimerServiceSettings"/> 中替换。 <br />
    /// </remarks>
    [ProviderHandlerHost(typeof(ITimerService), typeof(DefaultTimerBackend))]
    [UnityEngine.Scripting.Preserve]
    internal static partial class TimerService
    {
        #region 生命周期 [LIFECYCLE]

        /// <summary>
        /// 从 <see cref="TimerServiceSettings"/> 解析计时器处理器。
        /// </summary>
        /// <remarks>
        /// 由生成的懒装配链调用（预热在入图期、懒加载在世界就绪后）；解析出的实例经容器登记契约绑定。
        /// </remarks>
        /// <returns>settings 中配置的后端；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static ITimerService GetHandlerFromSettings()
        {
            return TimerServiceSettings.TimerServiceHandler;
        }

        #endregion

    }
}
