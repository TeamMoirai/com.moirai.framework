using System.Diagnostics;
using Moirai.Atropos;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// UI 操作调度约束（内部）：主线程亲和断言；转场超时调度随 R2 缓存/计时接入。
    /// </summary>
    /// <remarks>
    /// 开发期直接断言，发布版整体裁剪；跨线程兜底由调用处显式判断 <see cref="MainThreadDispatcher.IsMainThread"/> 后派发或丢弃。
    /// </remarks>
    internal static class UIOperationScheduler
    {
        /// <summary>
        /// 断言处于主线程。仅编辑器与开发构建生效，发布构建调用点整体裁剪。
        /// </summary>
        /// <remarks>
        /// 断言通过的主线程快路径零分配：消息插值只在失败分支构造，避免每帧 GC 抖动。
        /// </remarks>
        /// <param name="where">调用点标识，出现在断言消息中。</param>
        [Conditional("UNITY_EDITOR")]
        [Conditional("DEVELOPMENT_BUILD")]
        public static void AssertMainThread(string where)
        {
            if (!MainThreadDispatcher.IsMainThread)
            {
                UnityEngine.Assertions.Assert.IsTrue(false,
                    $"[UI] {where} 必须在主线程调用：窗口账本与协调器状态无跨线程保护。" +
                    "后台线程/回调请经 MainThreadDispatcher.Post 包一层。");
            }
        }
    }
}
