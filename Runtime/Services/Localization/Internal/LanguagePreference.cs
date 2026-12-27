using UnityEngine;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 语言偏好检测链：命令行参数 → 编辑器语言 → 本地存档 → 系统语言，给出「用户要哪门语言」的原值与来路。
    /// </summary>
    /// <remarks>
    /// 只出原值与来源，不判可用性；可用语言的真相源是数据源自报的语言列。 <br />
    /// 值被采信的顺序固定：前一路给出有效值后不再往下走。 <br />
    /// 编辑器语言仅在编辑器内参与检测。
    /// </remarks>
    internal static class LanguagePreference
    {
        /// <summary>
        /// 走一遍检测链。
        /// </summary>
        /// <returns>语言原值（Name 或 Code）与来路（CommandLine / EditorSetting / SavedSetting / SystemLanguage）。</returns>
        internal static (string Raw, string Source) Detect()
        {
            var commandLine = CommandLineUtility.GetForceLanguage();
            if (!string.IsNullOrEmpty(commandLine)) return (commandLine, "CommandLine");

#if UNITY_EDITOR
            var editorLanguage = LocalizationSettingsPolicy.EditorLanguage;
            if (!string.IsNullOrEmpty(editorLanguage) && !IsUnspecified(editorLanguage))
            {
                return (editorLanguage, "EditorSetting");
            }
#endif

            if (LocalizationSettingsPolicy.TryLoad(out var savedLanguage))
            {
                return (savedLanguage, "SavedSetting");
            }

            var systemLanguage = Application.systemLanguage;
            if (systemLanguage == SystemLanguage.Chinese) systemLanguage = SystemLanguage.ChineseSimplified;
            return (((Language)systemLanguage).Code, "SystemLanguage");
        }

        /// <summary>
        /// 判断一个语言设置值是否为「未选」哨兵（<see cref="Language.Unspecified"/> 的 Name 与 Code 两种写法都算）。
        /// </summary>
        /// <param name="setting">语言设置的原始值。</param>
        internal static bool IsUnspecified(string setting)
        {
            return LanguageUtility.TryGetBuiltIn(setting, out var language) && language == Language.Unspecified;
        }
    }
}
