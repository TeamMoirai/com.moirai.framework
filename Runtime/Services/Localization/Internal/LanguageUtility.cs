using System;
using System.Collections.Generic;
using System.Linq;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 语言表工具：按 Name 或 Code 解析内置语言，并把数据源自报的语言码序列解析成语言序列。
    /// </summary>
    /// <remarks>
    /// 内置语言的 Name 与 Code 互不重叠，两种写法都能唯一命中（不区分大小写）。 <br />
    /// 认不出的代码按自定义语言直通，列序不被重排。
    /// </remarks>
    internal static class LanguageUtility
    {
        private static readonly Dictionary<string, Language> s_ByName =
            Language.BuiltinLanguages.ToDictionary(_ => _.Name, _ => _, StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Language> s_ByCode =
            Language.BuiltinLanguages.ToDictionary(_ => _.Code, _ => _, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 按 Name 或 Code 精确解析内置语言，不做默认语言兜底。
        /// </summary>
        /// <param name="value">语言的 Name 或 Code。</param>
        /// <param name="language">命中的内置语言。</param>
        /// <returns>命中时为 <c>true</c>。</returns>
        internal static bool TryGetBuiltIn(string value, out Language language)
        {
            language = null;
            if (string.IsNullOrEmpty(value)) return false;

            return s_ByCode.TryGetValue(value, out language) || s_ByName.TryGetValue(value, out language);
        }

        /// <summary>
        /// 把自报的语言码序列解析成语言序列：去空码、去重码，认不出的代码按自定义语言直通。
        /// </summary>
        /// <param name="codes">数据源自报的语言码序列。</param>
        /// <returns>语言序列，顺序即输入序。</returns>
        internal static List<Language> Resolve(IReadOnlyList<string> codes)
        {
            var languages = new List<Language>(codes?.Count ?? 0);
            if (codes == null) return languages;

            for (var i = 0; i < codes.Count; i++)
            {
                var code = codes[i];
                if (string.IsNullOrEmpty(code)) continue;

                if (TryGetBuiltIn(code, out var builtIn))
                {
                    if (!languages.Contains(builtIn)) languages.Add(builtIn);
                    continue;
                }

                var custom = new Language(code, code);
                if (!languages.Contains(custom)) languages.Add(custom);
            }

            return languages;
        }

        /// <summary>
        /// 取语言码在自报序列里的下标：按语言身份比对（Name 与 Code 两种写法命中的是同一门语言）。
        /// </summary>
        /// <param name="codes">数据源自报的语言码序列。</param>
        /// <param name="languageCode">目标语言的 Code。</param>
        /// <returns>自报序列里的下标；没有该语言时为 -1。</returns>
        internal static int IndexOfCode(IReadOnlyList<string> codes, string languageCode)
        {
            if (codes == null || string.IsNullOrEmpty(languageCode)) return -1;

            for (var i = 0; i < codes.Count; i++)
            {
                var code = codes[i];
                if (code == languageCode) return i;
                if (TryGetBuiltIn(code, out var builtIn) && builtIn.Code == languageCode) return i;
            }

            return -1;
        }
    }
}
