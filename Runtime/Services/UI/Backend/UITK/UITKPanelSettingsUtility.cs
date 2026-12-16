#if UNITY_EDITOR
using System.IO;
using System.Text;
using Moirai.Atropos.UI.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>
    /// UITK 面板配置编辑器工具：主题样式表缺失时在 Settings/UITK 下生成默认主题与 PanelSettings 并绑定到 UI 设置。
    /// </summary>
    /// <remarks>
    /// 仅在编辑器编译；已有资产按路径复用，不覆盖用户文件。<br />
    /// Player 构建不参与生成，面板配置随 <see cref="UIServiceSettings"/> 的引用进包。
    /// </remarks>
    internal static class UITKPanelSettingsUtility
    {
        /// <summary>默认生成目录（项目相对路径）。</summary>
        internal const string SETTINGS_FOLDER = "Assets/Settings/UITK";

        /// <summary>默认主题样式表文件名。</summary>
        internal const string THEME_ASSET_NAME = "UnityDefaultRuntimeTheme.tss";

        /// <summary>默认面板配置文件名。</summary>
        internal const string PANEL_SETTINGS_ASSET_NAME = "UITKPanelSettings.asset";

        /// <summary>主题样式表模板内容：引入 Unity 默认运行时主题。</summary>
        internal const string THEME_TEMPLATE_CONTENT = "@import url(\"unity-theme://default\");\n";

        private const string SETTINGS_RESOURCE_PATH = "UIServiceSettings";

        /// <summary>延迟补建是否已排队。</summary>
        private static bool s_IsEnsureScheduled;

        /// <summary>待补建的 UI 设置资产。</summary>
        private static UIServiceSettings s_PendingSettings;

        /// <summary>
        /// 为后端登记录入项解析可用的面板配置：属主设置资产内缺少面板配置或主题时自动生成并回写。
        /// </summary>
        /// <param name="registration">UITK 后端配置项。</param>
        /// <returns>可用面板配置；登记项不属于设置资产或生成失败时为原引用（可能为空）。</returns>
        internal static PanelSettings EnsureForRegistration(UITKBackendRegistration registration)
        {
            if (registration == null)
            {
                return null;
            }

            var settings = Resources.Load<UIServiceSettings>(SETTINGS_RESOURCE_PATH);
            if (settings == null || !ContainsRegistration(settings, registration))
            {
                return registration.m_PanelSettings;
            }

            EnsureSettingsConfigured(settings);
            return registration.m_PanelSettings;
        }

        /// <summary>
        /// 在项目已启用 UITK 后端时补建主题配置并回写到 UI 设置资产。
        /// </summary>
        internal static void EnsureProjectSettingsConfigured()
        {
            var settings = Resources.Load<UIServiceSettings>(SETTINGS_RESOURCE_PATH);
            if (settings != null)
            {
                EnsureSettingsConfigured(settings);
            }
        }

        /// <summary>
        /// 宿主兜底解析带主题的面板配置：优先回写设置资产中的 UITK 登记项，无登记项时复用或生成默认面板配置资产。
        /// </summary>
        /// <returns>可用面板配置；生成失败为 <c>null</c>。</returns>
        internal static PanelSettings EnsureDefaultPanelSettings()
        {
            var settings = Resources.Load<UIServiceSettings>(SETTINGS_RESOURCE_PATH);
            if (settings != null)
            {
                EnsureSettingsConfigured(settings);
                var handlers = settings.EnabledHandlers;
                for (var i = 0; i < handlers.Count; i++)
                {
                    if (handlers[i] is UITKBackendRegistration registration
                        && registration.m_PanelSettings != null)
                    {
                        return registration.m_PanelSettings;
                    }
                }
            }

            return EnsurePanelSettingsAsset(SETTINGS_FOLDER);
        }

        /// <summary>
        /// 编辑器检视变更后延迟补建，避免导入/校验期间直接修改资产；仅对项目正规 UI 设置资产生效。
        /// </summary>
        /// <param name="settings">触发校验的设置资产。</param>
        internal static void ScheduleEnsureConfigured(UIServiceSettings settings)
        {
            if (settings == null)
            {
                return;
            }

            var canonicalSettings = Resources.Load<UIServiceSettings>(SETTINGS_RESOURCE_PATH);
            if (!ReferenceEquals(canonicalSettings, settings))
            {
                return;
            }

            s_PendingSettings = settings;
            if (s_IsEnsureScheduled)
            {
                return;
            }

            s_IsEnsureScheduled = true;
            EditorApplication.delayCall += RunScheduledEnsure;
        }

        /// <summary>
        /// 确保设置内所有 UITK 后端配置项都绑定带主题的面板配置，缺失时在指定目录生成资产。
        /// </summary>
        /// <param name="settings">UI 服务设置。</param>
        internal static void EnsureSettingsConfigured(UIServiceSettings settings)
        {
            EnsureSettingsConfigured(settings, SETTINGS_FOLDER);
        }

        /// <summary>
        /// 确保设置内所有 UITK 后端配置项都绑定带主题的面板配置，缺失时在指定目录生成资产。
        /// </summary>
        /// <param name="settings">UI 服务设置。</param>
        /// <param name="settingsFolder">生成目录（项目相对路径）。</param>
        internal static void EnsureSettingsConfigured(UIServiceSettings settings, string settingsFolder)
        {
            if (settings == null)
            {
                return;
            }

            var handlers = settings.EnabledHandlers;
            var isSettingsChanged = false;
            for (var i = 0; i < handlers.Count; i++)
            {
                if (!(handlers[i] is UITKBackendRegistration registration))
                {
                    continue;
                }

                var panelSettings = registration.m_PanelSettings;
                if (panelSettings == null)
                {
                    panelSettings = EnsurePanelSettingsAsset(settingsFolder);
                    if (panelSettings != null)
                    {
                        registration.m_PanelSettings = panelSettings;
                        isSettingsChanged = true;
                    }

                    continue;
                }

                EnsureThemeConfigured(panelSettings, settingsFolder);
            }

            if (isSettingsChanged && EditorUtility.IsPersistent(settings))
            {
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssetIfDirty(settings);
            }
        }

        /// <summary>
        /// 确保面板配置资产存在且带主题样式表：已有资产只补主题，不覆盖其余字段。
        /// </summary>
        /// <param name="settingsFolder">生成目录（项目相对路径）。</param>
        /// <returns>面板配置资产；生成失败为 <c>null</c>。</returns>
        internal static PanelSettings EnsurePanelSettingsAsset(string settingsFolder)
        {
            if (string.IsNullOrEmpty(settingsFolder))
            {
                return null;
            }

            var panelSettingsPath = settingsFolder + "/" + PANEL_SETTINGS_ASSET_NAME;
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(panelSettingsPath);
            if (panelSettings != null)
            {
                EnsureThemeConfigured(panelSettings, settingsFolder);
                return panelSettings;
            }

            if (File.Exists(Path.GetFullPath(panelSettingsPath)))
            {
                AssetDatabase.ImportAsset(panelSettingsPath, ImportAssetOptions.ForceSynchronousImport);
                panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(panelSettingsPath);
                if (panelSettings != null)
                {
                    EnsureThemeConfigured(panelSettings, settingsFolder);
                }

                return panelSettings;
            }

            var theme = EnsureThemeAsset(settingsFolder);
            if (theme == null)
            {
                return null;
            }

            EnsureFolder(settingsFolder);
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = Path.GetFileNameWithoutExtension(panelSettingsPath);
            panelSettings.themeStyleSheet = theme;
            AssetDatabase.CreateAsset(panelSettings, panelSettingsPath);
            AssetDatabase.SaveAssetIfDirty(panelSettings);
            Debug.Log($"[UITK] 已生成面板配置：{panelSettingsPath}");
            return panelSettings;
        }

        /// <summary>
        /// 确保面板配置带主题样式表；缺失时生成默认主题并回写。
        /// </summary>
        /// <param name="panelSettings">面板配置。</param>
        /// <param name="settingsFolder">主题生成目录（项目相对路径）。</param>
        /// <returns>发生修改为真。</returns>
        internal static bool EnsureThemeConfigured(PanelSettings panelSettings, string settingsFolder)
        {
            if (panelSettings == null || panelSettings.themeStyleSheet != null)
            {
                return false;
            }

            var theme = EnsureThemeAsset(settingsFolder);
            if (theme == null)
            {
                return false;
            }

            panelSettings.themeStyleSheet = theme;
            if (EditorUtility.IsPersistent(panelSettings))
            {
                EditorUtility.SetDirty(panelSettings);
                AssetDatabase.SaveAssetIfDirty(panelSettings);
            }

            return true;
        }

        /// <summary>
        /// 确保默认主题样式表资产存在；文件已存在时不覆盖。
        /// </summary>
        /// <param name="settingsFolder">主题生成目录（项目相对路径）。</param>
        /// <returns>主题样式表资产；导入失败为 <c>null</c>。</returns>
        internal static ThemeStyleSheet EnsureThemeAsset(string settingsFolder)
        {
            if (string.IsNullOrEmpty(settingsFolder))
            {
                return null;
            }

            var themePath = settingsFolder + "/" + THEME_ASSET_NAME;
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath);
            if (theme != null)
            {
                return theme;
            }

            var fullPath = Path.GetFullPath(themePath);
            if (!File.Exists(fullPath))
            {
                EnsureFolder(settingsFolder);
                File.WriteAllText(fullPath, THEME_TEMPLATE_CONTENT, new UTF8Encoding(false));
            }

            AssetDatabase.ImportAsset(themePath, ImportAssetOptions.ForceSynchronousImport);
            theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath);
            if (theme != null)
            {
                Debug.Log($"[UITK] 已生成主题样式表：{themePath}");
            }

            return theme;
        }

        /// <summary>
        /// 递归确保资产目录存在。
        /// </summary>
        /// <param name="folderPath">目录路径（项目相对路径）。</param>
        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            var parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
            var folderName = Path.GetFileName(folderPath);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(folderName))
            {
                return;
            }

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folderName);
        }

        /// <summary>
        /// 延迟补建入口：同一帧只排队一次，Play 流程中跳过。
        /// </summary>
        private static void RunScheduledEnsure()
        {
            EditorApplication.delayCall -= RunScheduledEnsure;
            s_IsEnsureScheduled = false;
            var settings = s_PendingSettings;
            s_PendingSettings = null;
            if (settings == null || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            EnsureSettingsConfigured(settings);
        }

        /// <summary>
        /// 判断后端配置项是否属于指定 UI 设置资产。
        /// </summary>
        /// <param name="settings">UI 服务设置。</param>
        /// <param name="registration">后端配置项。</param>
        /// <returns>属于该设置为真。</returns>
        private static bool ContainsRegistration(UIServiceSettings settings, UITKBackendRegistration registration)
        {
            var handlers = settings.EnabledHandlers;
            for (var i = 0; i < handlers.Count; i++)
            {
                if (ReferenceEquals(handlers[i], registration))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
#endif
