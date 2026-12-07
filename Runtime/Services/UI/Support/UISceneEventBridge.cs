using System;
using Moirai.Atropos.Scene;

namespace Moirai.Atropos.UI.Support
{
    /// <summary>
    /// UI 侧场景生命周期事件桥（内部）：UI 模块对 <see cref="SceneService.onMainSceneChanged"/> 的唯一挂接点。
    /// </summary>
    /// <remarks>
    /// 主场景切换事件当前仍为 App 投影静态事件（实例契约未携带），而 UI 服务根目录文件受门面引用守卫约束， <br />
    /// 故统一经本桥订阅/退订；若后续事件迁入实例契约，由此处同步收口。
    /// </remarks>
    internal static class UISceneEventBridge
    {
        /// <summary>
        /// 订阅主场景切换；先退订再订阅保证幂等。
        /// </summary>
        /// <param name="callback">主场景切换回调。</param>
        public static void AddMainSceneChanged(Action<string> callback)
        {
            SceneService.onMainSceneChanged -= callback;
            SceneService.onMainSceneChanged += callback;
        }

        /// <summary>
        /// 退订主场景切换。
        /// </summary>
        /// <param name="callback">主场景切换回调。</param>
        public static void RemoveMainSceneChanged(Action<string> callback)
        {
            SceneService.onMainSceneChanged -= callback;
        }
    }
}
