using System;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 内联本地化标记扫描器：把字符串里的 <c>{l10n:ID}</c>、<c>{i18n:ID}</c>、<c>{g11n:ID}</c> 标记替换为译文。
    /// </summary>
    /// <remarks>
    /// 单遍扫描、无正则：无标记或全部标记未解析时零分配直返原串。 <br />
    /// 前缀大小写不敏感；未解析的标记（解析器返回 <c>null</c>）原样保留。 <br />
    /// 标记外的任意 <c>{foo:bar}</c> 不被当成译文标记。
    /// </remarks>
    internal static class LocalizationMarker
    {
        /// <summary>标记 ID 解析器：入参为 ID 切片，返回译文；<c>null</c> 表示未解析。</summary>
        internal delegate string Resolver(ReadOnlySpan<char> id);

        private static readonly string[] s_Prefixes = { "l10n", "i18n", "g11n" };

        /// <summary>
        /// 把字符串中的本地化标记替换为译文。
        /// </summary>
        /// <param name="format">含标记的原始字符串。</param>
        /// <param name="resolver">ID 切片 → 译文；返回 <c>null</c> 时该标记原样保留。</param>
        /// <returns>无替换时返回原串实例；否则返回拼装结果。</returns>
        internal static string Replace(string format, Resolver resolver)
        {
            if (string.IsNullOrEmpty(format)) return format;

            IStringBuilder builder = null;
            var cursor = 0;
            var search = 0;
            while (search < format.Length)
            {
                var open = format.IndexOf('{', search);
                if (open < 0) break;

                if (!TryReadMarker(format, open, out var idStart, out var idEnd, out var markerEnd))
                {
                    search = open + 1;
                    continue;
                }

                while (idStart < idEnd && char.IsWhiteSpace(format[idStart])) idStart++;
                while (idEnd > idStart && char.IsWhiteSpace(format[idEnd - 1])) idEnd--;

                var replacement = resolver(format.AsSpan(idStart, idEnd - idStart));
                if (replacement != null)
                {
                    builder ??= StringUtility.CreateStringBuilder(format.Length);
                    builder.Append(format, cursor, open - cursor);
                    builder.Append(replacement);
                    cursor = markerEnd;
                }

                search = markerEnd;
            }

            if (builder == null) return format;

            builder.Append(format, cursor, format.Length - cursor);
            return builder.ToStringAndDispose();
        }

        /// <summary>
        /// 识别 <paramref name="format"/> 中自 <paramref name="openIndex"/> 起的本地化标记。
        /// </summary>
        private static bool TryReadMarker(string format, int openIndex, out int idStart, out int idEnd, out int markerEnd)
        {
            idStart = 0;
            idEnd = 0;
            markerEnd = 0;

            var prefixStart = openIndex + 1;
            var prefixLength = 0;
            for (var p = 0; p < s_Prefixes.Length; p++)
            {
                prefixLength = MatchPrefix(format, prefixStart, s_Prefixes[p]);
                if (prefixLength != 0) break;
            }

            if (prefixLength == 0) return false;

            var colon = prefixStart + prefixLength;
            if (colon >= format.Length || format[colon] != ':') return false;

            var close = format.IndexOf('}', colon + 1);
            if (close < 0) return false;

            idStart = colon + 1;
            idEnd = close;
            markerEnd = close + 1;
            return true;
        }

        /// <summary>
        /// 比较小写前缀（位或小写化只对 A-Z 生效）。
        /// </summary>
        /// <returns>命中返回前缀长度，未命中返回 0。</returns>
        private static int MatchPrefix(string value, int offset, string lowerPrefix)
        {
            if (offset + lowerPrefix.Length > value.Length) return 0;

            for (var i = 0; i < lowerPrefix.Length; i++)
            {
                if ((value[offset + i] | 0x20) != lowerPrefix[i]) return 0;
            }

            return lowerPrefix.Length;
        }
    }
}
