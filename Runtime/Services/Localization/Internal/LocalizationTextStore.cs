using System;
using System.Collections.Generic;

namespace Moirai.Atropos.Localization
{
    /// <summary>
    /// 本地化词条存储：以语言头加按列懒装载的词条列持有数据，并按语言列下标解析译文。
    /// </summary>
    /// <remarks>
    /// 语言头即数据源自报的语言序列，列下标与语言头对齐；未装载的列以空位占位。 <br />
    /// 装载列时剔除空白格：空白格不进查找表，只把 key 记入留空集合，查询热路径因此只有一次字典查找。 <br />
    /// 空字典是「已装载的空列」，与「尚未装载」是两种状态。 <br />
    /// 本类不打日志、不解析语言，结果一律以返回值交给调用方。
    /// </remarks>
    internal sealed class LocalizationTextStore
    {
        private static readonly Dictionary<string, string> EMPTY_COLUMN = new Dictionary<string, string>(0, StringComparer.Ordinal);
        private static readonly IReadOnlyList<Language> s_EmptyHeader = Array.AsReadOnly(Array.Empty<Language>());

        private Language[] _languages = Array.Empty<Language>();
        private IReadOnlyList<Language> _languagesView = s_EmptyHeader;
        private Column[] _columns;
        private long _residentChars;
        private int _generation;

        /// <summary>单门语言的已装载列。</summary>
        private sealed class Column
        {
            internal readonly Dictionary<string, string> Lookup;
            internal readonly HashSet<string> BlankKeys;

            /// <summary>本列常驻译文的字符数；同一列被再次换入时据此扣回旧值。</summary>
            internal readonly long ResidentChars;

            internal Column(Dictionary<string, string> lookup, HashSet<string> blankKeys, long residentChars)
            {
                Lookup = lookup;
                BlankKeys = blankKeys;
                ResidentChars = residentChars;
            }

            /// <summary>词条是否存在（留空的 key 也算存在）。</summary>
            internal bool ContainsKey(string key)
            {
                return Lookup.ContainsKey(key) || (BlankKeys != null && BlankKeys.Contains(key));
            }
        }

        /// <summary>换批世代号：每次重置语言头或换入新列自增。</summary>
        internal int Generation => _generation;

        /// <summary>语言头，顺序即数据源自报序；只读视图，调用方无法强转回数组改写表头。</summary>
        internal IReadOnlyList<Language> Languages => _languagesView;

        /// <summary>语言数。</summary>
        internal int LanguageCount => _languages.Length;

        /// <summary>常驻译文总字符数（UTF-16 每字符 2 字节，不含字符串对象头）。</summary>
        internal long ResidentChars => _residentChars;

        /// <summary>
        /// 设定语言头，并把全部列标记为未装载。
        /// </summary>
        /// <param name="languages">数据源自报的语言序列。</param>
        internal void Begin(IReadOnlyList<Language> languages)
        {
            var count = languages?.Count ?? 0;
            if (count == 0)
            {
                Clear();
                return;
            }

            _languages = new Language[count];
            for (var i = 0; i < count; i++) _languages[i] = languages[i];
            _languagesView = Array.AsReadOnly(_languages);

            _columns = new Column[count];
            _residentChars = 0;
            _generation++;
        }

        /// <summary>
        /// 丢弃全部已装载列，语言头保持不变。
        /// </summary>
        internal void ClearColumns()
        {
            if (_columns == null) return;

            Array.Clear(_columns, 0, _columns.Length);
            _residentChars = 0;
            _generation++;
        }

        /// <summary>
        /// 清空到未装载态。
        /// </summary>
        internal void Clear()
        {
            _languages = Array.Empty<Language>();
            _languagesView = s_EmptyHeader;
            _columns = null;
            _residentChars = 0;
            _generation++;
        }

        /// <summary>
        /// 取语言在语言头内的下标。
        /// </summary>
        /// <param name="language">目标语言。</param>
        /// <returns>语言列下标；不在语言头内时为 -1。</returns>
        internal int IndexOf(Language language)
        {
            if (language == null) return -1;

            var languages = _languages;
            for (var i = 0; i < languages.Length; i++)
            {
                if (languages[i] == language) return i;
            }

            return -1;
        }

        /// <summary>
        /// 按 Name 或 Code 在语言头内查找语言（不区分大小写）；内置语言与自定义语言一视同仁。
        /// </summary>
        /// <param name="value">语言的 Name 或 Code。</param>
        /// <param name="language">命中的语言头条目。</param>
        /// <returns>语言头内有该语言时为 <c>true</c>。</returns>
        internal bool TryFind(string value, out Language language)
        {
            if (!string.IsNullOrEmpty(value))
            {
                var languages = _languages;
                for (var i = 0; i < languages.Length; i++)
                {
                    var candidate = languages[i];
                    if (string.Equals(candidate.Code, value, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(candidate.Name, value, StringComparison.OrdinalIgnoreCase))
                    {
                        language = candidate;
                        return true;
                    }
                }
            }

            language = null;
            return false;
        }

        /// <summary>
        /// 取语言头内指定下标的语言。
        /// </summary>
        /// <param name="index">语言列下标。</param>
        internal Language LanguageAt(int index) => _languages[index];

        /// <summary>
        /// 指定语言的列是否已装载（含「已装载的空列」）。
        /// </summary>
        /// <param name="index">语言列下标。</param>
        internal bool IsColumnLoaded(int index)
        {
            return _columns != null && (uint)index < (uint)_columns.Length && _columns[index] != null;
        }

        /// <summary>
        /// 换入一门语言的列；<c>null</c> 列视为「已装载的空列」，同一列再次换入时扣回旧列的常驻字符。
        /// </summary>
        /// <param name="index">语言列下标。</param>
        /// <param name="column">key → 译文。</param>
        internal void ApplyColumn(int index, IReadOnlyDictionary<string, string> column)
        {
            var source = column ?? EMPTY_COLUMN;
            var lookup = new Dictionary<string, string>(source.Count, StringComparer.Ordinal);
            HashSet<string> blankKeys = null;
            long residentChars = 0;
            foreach (var pair in source)
            {
                var text = pair.Value;
                if (string.IsNullOrWhiteSpace(text))
                {
                    blankKeys ??= new HashSet<string>(StringComparer.Ordinal);
                    blankKeys.Add(pair.Key);
                    continue;
                }

                lookup[pair.Key] = text;
                residentChars += text.Length;
            }

            var previous = _columns[index];
            _columns[index] = new Column(lookup, blankKeys, residentChars);
            _residentChars += residentChars - (previous?.ResidentChars ?? 0);
            _generation++;
        }

        /// <summary>
        /// 取指定语言列的译文。
        /// </summary>
        /// <param name="key">词条 ID。</param>
        /// <param name="columnIndex">语言列下标。</param>
        /// <returns>译文；列未装载、词条缺失或留空时为 <c>null</c>。</returns>
        internal string Resolve(string key, int columnIndex)
        {
            if (string.IsNullOrEmpty(key) || _columns == null || (uint)columnIndex >= (uint)_columns.Length) return null;

            var column = _columns[columnIndex];
            if (column == null) return null;

            column.Lookup.TryGetValue(key, out var text);
            return text;
        }

        /// <summary>
        /// 词条是否存在于任一已装载的列（留空的词条也算存在）。
        /// </summary>
        /// <param name="key">词条 ID。</param>
        internal bool HasKey(string key)
        {
            if (string.IsNullOrEmpty(key) || _columns == null) return false;

            for (var i = 0; i < _columns.Length; i++)
            {
                var column = _columns[i];
                if (column != null && column.ContainsKey(key)) return true;
            }

            return false;
        }

        /// <summary>
        /// 取已装载列中最大的词条数（各语言列通常同键，取最大即并集规模）。
        /// </summary>
        internal int GetEntryCount()
        {
            if (_columns == null) return 0;

            var max = 0;
            for (var i = 0; i < _columns.Length; i++)
            {
                var column = _columns[i];
                if (column == null) continue;

                var count = column.Lookup.Count + (column.BlankKeys?.Count ?? 0);
                if (count > max) max = count;
            }

            return max;
        }
    }
}
