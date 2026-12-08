using System.Collections.Generic;
using Moirai.Atropos.UI.Runtime;

namespace Moirai.Atropos.UI
{
    /// <summary>
    /// UI 域设置政策：门面与构建器读取 <see cref="UIServiceSettings"/> 的唯一入口。
    /// </summary>
    internal static class UISettingsPolicy
    {
        /// <summary>UI 服务设置实例（缺失时由设置基座按编辑器自动创建 / Player 回退代码默认值）。</summary>
        internal static UIServiceSettings Settings => UIServiceSettings.Instance;

        /// <summary>启用的后端清单（首项即默认后端）。</summary>
        internal static IReadOnlyList<UIBackendRegistration> EnabledHandlers => Settings.EnabledHandlers;

        /// <summary>内置资源窗在 Resources 下的父目录。</summary>
        internal static string ResourcesFolder => Settings.ResourcesFolder;

        /// <summary>全部 UI 对象统一使用的层。</summary>
        internal static int UILayer => Settings.UILayer;

        /// <summary>开 / 关转场超时秒数；不大于 0 表示不限。</summary>
        internal static float TransitionTimeoutSeconds => Settings.TransitionTimeoutSeconds;
    }
}
