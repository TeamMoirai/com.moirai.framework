using System;
using System.Collections.Generic;

namespace Moirai.Atropos.Debugger
{
    /// <summary>
    /// <see cref="IDebuggerService"/> 的面板注册与日志便捷扩展。
    /// </summary>
    public static class DebuggerServiceExtensions
    {
        /// <summary>以流式构建器注册自定义调试面板。</summary>
        public static void RegisterPanel(this IDebuggerService debugger, string path, Action<DebugPanelBuilder> configure)
        {
            if (configure == null)
            {
                throw new GameException("Panel configure delegate is invalid.");
            }

            debugger.RegisterDebuggerWindow(path, new DebugPanel(path), configure);
        }

        /// <summary>注册服务调试视图。</summary>
        public static void RegisterDebugView(this IDebuggerService debugger, string path, ServiceDebugView view)
        {
            if (view == null)
            {
                throw new GameException("Service debug view is invalid.");
            }

            debugger.RegisterDebuggerWindow(path, new IMGUIDebuggerWindow(view));
        }

        /// <summary>获取记录的所有日志。</summary>
        public static void GetRecentLogs(this IDebuggerService debugger, List<LogNode> results)
            => debugger.LogCapture?.GetRecentLogs(results);

        /// <summary>获取记录的最近日志。</summary>
        public static void GetRecentLogs(this IDebuggerService debugger, List<LogNode> results, int count)
            => debugger.LogCapture?.GetRecentLogs(results, count);
    }
}
