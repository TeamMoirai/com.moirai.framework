using System;

namespace Moirai.Atropos.Scene
{
    /// <summary>
    /// 场景服务注册描述符与生命周期事件宿主；用户面经 <see cref="GameApp.Scene"/> 访问。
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

        /// <summary>清空生命周期静态事件（后端 OnShutdown 经钩子调用）。</summary>
        internal static void Internal_ClearLifecycleEvents()
        {
            onMainSceneChanged = null;
            onSubSceneLoaded = null;
            onSubSceneUnloaded = null;
        }

        #endregion

        #region 事件 [EVENTS]

        /// <summary>主场景切换完成（参数为归一化场景短名）。</summary>
        public static event Action<string> onMainSceneChanged;

        /// <summary>子场景加载完成（参数为归一化场景短名）。</summary>
        public static event Action<string> onSubSceneLoaded;

        /// <summary>子场景卸载完成（参数为归一化场景短名）。</summary>
        public static event Action<string> onSubSceneUnloaded;

        /// <summary>触发主场景切换事件（由处理器在加载收尾时调用）。</summary>
        internal static void InvokeMainSceneChangedEvent(string sceneName) => RaiseEvent(onMainSceneChanged, sceneName);

        /// <summary>触发子场景加载完成事件（由处理器在加载收尾时调用）。</summary>
        internal static void InvokeSubSceneLoadedEvent(string sceneName) => RaiseEvent(onSubSceneLoaded, sceneName);

        /// <summary>触发子场景卸载完成事件（由处理器在卸载收尾时调用）。</summary>
        internal static void InvokeSubSceneUnloadedEvent(string sceneName) => RaiseEvent(onSubSceneUnloaded, sceneName);

        private static void RaiseEvent(Action<string> handlers, string sceneName)
        {
            if (handlers == null) return;

            var invocationList = handlers.GetInvocationList();
            for (var i = 0; i < invocationList.Length; i++)
            {
                try
                {
                    ((Action<string>)invocationList[i]).Invoke(sceneName);
                }
                catch (Exception ex)
                {
                    LogUtility.Error("Scene event handler threw an exception. Handler: {0}, error: {1}",
                        invocationList[i].Method.DeclaringType?.Name, ex);
                }
            }
        }

        #endregion
    }
}
