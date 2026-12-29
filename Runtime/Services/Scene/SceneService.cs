namespace Moirai.Atropos.Scene
{
    /// <summary>
    /// 场景服务注册描述符；用户面经 <see cref="GameApp.Scene"/> 访问。生命周期事件由后端实例承载。
    /// </summary>
    [ProviderHandlerHost(typeof(ISceneService), typeof(DefaultSceneBackend))]
    internal static partial class SceneService
    {
        #region 生命周期钩子 [LIFECYCLE HOOKS]

        /// <summary>
        /// 从 <see cref="SceneServiceSettings"/> 解析场景处理器。
        /// </summary>
        /// <returns>settings 中配置的处理器；未配置时返回 <c>null</c> 回退到 <see cref="CreateDefaultHandler"/>。</returns>
        private static ISceneService GetHandlerFromSettings()
        {
            return SceneServiceSettings.SceneServiceHandler;
        }

        #endregion
    }
}
