using System;
using Moirai.Atropos.Scene;

namespace Moirai.Atropos.UI.Support
{
    /// <summary>
    /// UI 侧场景生命周期事件桥（内部）：UI 模块对场景服务实例事件 <see cref="ISceneService.onMainSceneChanged"/> 的唯一挂接点。
    /// </summary>
    /// <remarks>
    /// 订阅落在传入的 <see cref="ISceneService"/> 实例上（来自本服务的 Context，不跨世界回落默认世界）；
    /// 引擎未注册场景服务时为空操作，桥接方法对 <c>null</c> 安全。
    /// </remarks>
    internal static class UISceneEventBridge
    {
        /// <summary>
        /// 订阅主场景切换；先退订再订阅保证幂等。
        /// </summary>
        /// <param name="scene">所属服务上下文解析出的场景服务实例；缺失时忽略。</param>
        /// <param name="callback">主场景切换回调。</param>
        public static void AddMainSceneChanged(ISceneService scene, Action<string> callback)
        {
            if (scene == null || callback == null) return;
            scene.onMainSceneChanged -= callback;
            scene.onMainSceneChanged += callback;
        }

        /// <summary>
        /// 退订主场景切换。
        /// </summary>
        /// <param name="scene">订阅时使用的场景服务实例；缺失时忽略。</param>
        /// <param name="callback">主场景切换回调。</param>
        public static void RemoveMainSceneChanged(ISceneService scene, Action<string> callback)
        {
            if (scene == null || callback == null) return;
            scene.onMainSceneChanged -= callback;
        }
    }
}
