using System;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// <see cref="ILocalizationService"/> 的便捷扩展：标记解析、预加载与旧门面语言辅助。
    /// </summary>
    public static class LocalizationServiceExtensions
    {
        /// <summary>异步预加载本地化数据（等价 <see cref="ILocalizationService.LoadAsync"/>）。</summary>
        public static UniTask PreloadAsync(this ILocalizationService localization) => localization.LoadAsync();

        /// <summary>
        /// 返回本地化后的字符串：把 <b>{l10n:ID}</b>/<b>{i18n:ID}</b>/<b>{g11n:ID}</b> 标记替换为本地化条目。
        /// </summary>
        /// <remarks>未解析的标记（ID 不存在或解析失败）原样保留；无标记时零分配直返原串。</remarks>
        public static string Localize(this ILocalizationService localization, string format)
        {
            if (string.IsNullOrEmpty(format)) return format;

            return LocalizationMarker.Replace(format, span =>
            {
                string id = span.ToString();
                try
                {
                    return localization.TryGetTextFromId(id, out string text) ? text : null;
                }
                catch (Exception ex)
                {
                    LogUtility.Fatal("Failed to resolve localization for ID: {0}. Error: {1}", id, ex);
                    return null;
                }
            });
        }

        /// <summary>根据 Name 或 Code 获取语言；无法识别时返回默认语言。</summary>
        public static Language ToLanguage(this ILocalizationService localization, string str, bool onlySupported)
        {
            if (string.IsNullOrEmpty(str)) return LocalizationService.DefaultLanguage;

            var engine = (localization as ILocalizationEngineAccess)?.Engine;
            if (onlySupported && engine != null) return engine.ResolvePreference(str);

            return LanguageUtility.TryGetBuiltIn(str, out var language) ? language : LocalizationService.DefaultLanguage;
        }

        /// <summary>获取当前使用的语言。</summary>
        public static Language GetCurrentLanguage(this ILocalizationService localization, bool onlySupported, ref string settingSource)
        {
            var engine = (localization as ILocalizationEngineAccess)?.Engine;
            var detected = engine != null ? engine.CapturePreference() : LanguagePreference.Detect();
            settingSource = detected.Source;
            return localization.ToLanguage(detected.Raw, onlySupported);
        }
    }
}
