using Moirai.Atropos.UI.UITK;
using UnityEditor;

namespace Moirai.Atropos.UI.UITK.Editor
{
    /// <summary>
    /// 编辑器加载钩子：域重载后为已启用的 UITK 后端补建主题与面板配置并回写到 UI 设置。
    /// </summary>
    [InitializeOnLoad]
    internal static class UITKThemeProvisioningHook
    {
        /// <summary>
        /// 域重载后排队一次补建检查。
        /// </summary>
        static UITKThemeProvisioningHook()
        {
            EditorApplication.delayCall += EnsureOnEditorLoad;
        }

        /// <summary>
        /// 空闲帧补建检查；进入 Play 流程后交由后端解析路径兜底。
        /// </summary>
        private static void EnsureOnEditorLoad()
        {
            EditorApplication.delayCall -= EnsureOnEditorLoad;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            UITKPanelSettingsUtility.EnsureProjectSettingsConfigured();
        }
    }
}
