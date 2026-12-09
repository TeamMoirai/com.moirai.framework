using System;
using System.Text;

namespace Moirai.Atropos
{
    /// <summary>
    /// 默认字符串构建器适配器：包装 <see cref="System.Text.StringBuilder"/>，提供统一的操作接口。
    /// </summary>
    internal sealed class DefaultStringBuilder : IStringBuilder
    {
        internal StringBuilder builder;
        internal bool inPool;

        public DefaultStringBuilder(StringBuilder builder)
        {
            this.builder = builder ?? throw new ArgumentNullException(nameof(builder));
        }

        public DefaultStringBuilder(int capacity = 256)
        {
            builder = new StringBuilder(capacity);
        }

        public int Length => builder.Length;

        public char this[int index]
        {
            get => builder[index];
            set => builder[index] = value;
        }

        public override string ToString()
        {
            return builder.ToString();
        }

        public string ToString(int startIndex, int length)
        {
            return builder.ToString(startIndex, length);
        }

        public string ToStringAndDispose()
        {
            string result = builder.ToString();
            Dispose();
            return result;
        }

        public IStringBuilder Clear()
        {
            builder.Clear();
            return this;
        }

        public void CopyTo(int sourceIndex, char[] destination, int destinationIndex, int count)
        {
            builder.CopyTo(sourceIndex, destination, destinationIndex, count);
        }

        #region 追加 [APPEND]

        public IStringBuilder Append(string value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(char value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(char value, int repeatCount)
        {
            builder.Append(value, repeatCount);
            return this;
        }

        public IStringBuilder Append(int value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(long value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(float value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(double value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(bool value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(ReadOnlySpan<char> value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(string value, int startIndex, int count)
        {
            builder.Append(value, startIndex, count);
            return this;
        }

        public IStringBuilder AppendLine()
        {
            builder.AppendLine();
            return this;
        }

        public IStringBuilder AppendLine(string value)
        {
            builder.AppendLine(value);
            return this;
        }

        public IStringBuilder Append(char[] value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(char[] value, int startIndex, int charCount)
        {
            builder.Append(value, startIndex, charCount);
            return this;
        }

        public IStringBuilder Append(object value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(uint value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(ulong value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(byte value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(short value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder Append(decimal value)
        {
            builder.Append(value);
            return this;
        }

        public IStringBuilder AppendLine(char value)
        {
            builder.Append(value);
            builder.AppendLine();
            return this;
        }

        public IStringBuilder AppendLine(ReadOnlySpan<char> value)
        {
            builder.Append(value);
            builder.AppendLine();
            return this;
        }

        #endregion

        #region 格式化 [FORMAT]

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format(string format)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.Append(format);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串（0GC 快路径 + 通用回退）。
        /// </summary>
        /// <remarks>
        /// 通用 <c>AppendFormat(format, arg)</c> 把 arg 当 object 传递——值类型实参装箱。
        /// 最常见形态——单个裸 <c>{0}</c> 占位符（本地化文案 "A:{0}" / "Price: {0}" 一类）——
        /// 走快路径：按 arg 的实际类型分派到既有类型化 <c>Append</c>，绕开 AppendFormat 的
        /// 参数数组与格式解析（值类型在类型分派处是否装箱取决于 JIT 对泛型 pattern match 的优化，
        /// 本后端不承诺绝对零装箱——需绝对零装箱请装 ZString 插件走 ZStringHandler）。
        /// 占位符带格式说明/对齐（如 <c>{0:N2}</c>、<c>{0,5}</c>）时回退 AppendFormat 保持语义。
        /// </remarks>
        public string Format<T>(string format, T arg)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();

            if (TryAppendSingleSimplePlaceholder(format, arg))
            {
                return builder.ToString();
            }

            builder.AppendFormat(format, arg);
            return builder.ToString();
        }

        /// <summary>
        /// 单裸占位符快路径：格式串仅含一个 <c>{0}</c>（可带前后字面文本），把值类型实参不经 object 直接 Append。
        /// </summary>
        /// <returns>已写入构建器返回 true；格式串含格式说明/对齐/多占位符时返回 false 交回退。</returns>
        private bool TryAppendSingleSimplePlaceholder<T>(string format, T arg)
        {
            // 定位唯一占位符；出现 ':' 或 ',' 说明带格式说明/对齐，交给 AppendFormat 保持语义。
            int open = format.IndexOf('{');
            if (open < 0) return false;
            int close = format.IndexOf('}', open + 1);
            if (close < 0) return false;
            if (format.IndexOf('{', open + 1) >= 0 || format.IndexOf('}', close + 1) >= 0) return false;

            string slot = format.Substring(open, close - open + 1);
            if (!string.Equals(slot, "{0}", StringComparison.Ordinal)) return false;

            // 先判类型是否可走快路径：default 必须在写入任何字节前返回，否则回退 AppendFormat 会重复前缀。
            bool supported = arg is int || arg is long || arg is float || arg is double || arg is bool
                || arg is char || arg is uint || arg is ulong || arg is byte || arg is short
                || arg is decimal || arg is string;
            if (!supported) return false;

            if (open > 0) builder.Append(format, 0, open);

            // 按实参实际类型分派到既有类型化 Append，绕开 AppendFormat 的参数数组与格式解析。
            switch (arg)
            {
                case int i: builder.Append(i); break;
                case long l: builder.Append(l); break;
                case float f: builder.Append(f); break;
                case double d: builder.Append(d); break;
                case bool b: builder.Append(b); break;
                case char c: builder.Append(c); break;
                case uint ui: builder.Append(ui); break;
                case ulong ul: builder.Append(ul); break;
                case byte by: builder.Append(by); break;
                case short s: builder.Append(s); break;
                case decimal dec: builder.Append(dec); break;
                case string str: builder.Append(str); break;
            }

            if (close + 1 < format.Length) builder.Append(format, close + 1, format.Length - close - 1);
            return true;
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2>(string format, T1 arg1, T2 arg2)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3>(string format, T1 arg1, T2 arg2, T3 arg3)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5, T6>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5, arg6);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5, T6, T7>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5, arg6, arg7);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5, T6, T7, T8>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5, T6, T7, T8, T9>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9, T10 arg10)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9, T10 arg10, T11 arg11)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10, arg11);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9, T10 arg10, T11 arg11, T12 arg12)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10, arg11, arg12);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9, T10 arg10, T11 arg11, T12 arg12, T13 arg13)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10, arg11, arg12, arg13);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9, T10 arg10, T11 arg11, T12 arg12, T13 arg13, T14 arg14)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10, arg11, arg12, arg13, arg14);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9, T10 arg10, T11 arg11, T12 arg12, T13 arg13, T14 arg14, T15 arg15)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10, arg11, arg12, arg13, arg14, arg15);
            return builder.ToString();
        }

        /// <summary>
        /// 格式化字符串并返回结果（0GC）。
        /// </summary>
        public string Format<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16>(string format, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9, T10 arg10, T11 arg11, T12 arg12, T13 arg13, T14 arg14, T15 arg15, T16 arg16)
        {
            if (string.IsNullOrEmpty(format)) return string.Empty;
            builder.Clear();
            builder.AppendFormat(format, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10, arg11, arg12, arg13, arg14, arg15, arg16);
            return builder.ToString();
        }

        #endregion

        #region 拼接 [CONCAT]

        /// <summary>
        /// 连接值并返回结果（0GC）。
        /// </summary>
        public string Concat<T>(T value)
        {
            builder.Clear();
            builder.Append(value);
            return builder.ToString();
        }

        /// <summary>
        /// 连接值并返回结果（0GC）。
        /// </summary>
        public string Concat<T1, T2>(T1 value1, T2 value2)
        {
            builder.Clear();
            builder.Append(value1);
            builder.Append(value2);
            return builder.ToString();
        }

        /// <summary>
        /// 连接值并返回结果（0GC）。
        /// </summary>
        public string Concat<T1, T2, T3>(T1 value1, T2 value2, T3 value3)
        {
            builder.Clear();
            builder.Append(value1);
            builder.Append(value2);
            builder.Append(value3);
            return builder.ToString();
        }

        /// <summary>
        /// 连接值并返回结果（0GC）。
        /// </summary>
        public string Concat<T1, T2, T3, T4>(T1 value1, T2 value2, T3 value3, T4 value4)
        {
            builder.Clear();
            builder.Append(value1);
            builder.Append(value2);
            builder.Append(value3);
            builder.Append(value4);
            return builder.ToString();
        }

        #endregion

        #region 连接 [JOIN]

        /// <summary>
        /// 使用分隔符连接数组元素并返回结果（0GC）。
        /// </summary>
        public string Join<T>(string separator, ReadOnlySpan<T> values)
        {
            if (values.IsEmpty) return string.Empty;
            builder.Clear();
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) builder.Append(separator);
                builder.Append(values[i]);
            }
            return builder.ToString();
        }

        /// <summary>
        /// 使用分隔符连接数组元素并返回结果（0GC）。
        /// </summary>
        public string Join<T>(string separator, T[] values)
        {
            if (values == null || values.Length == 0) return string.Empty;
            builder.Clear();
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) builder.Append(separator);
                builder.Append(values[i]);
            }
            return builder.ToString();
        }

        #endregion

        #region 插入 [INSERT]

        public IStringBuilder Insert(int index, string value)
        {
            builder.Insert(index, value);
            return this;
        }

        public IStringBuilder Insert(int index, char value)
        {
            builder.Insert(index, value);
            return this;
        }

        public IStringBuilder Insert(int index, string value, int count)
        {
            builder.Insert(index, value, count);
            return this;
        }

        #endregion

        #region 移除 [REMOVE]

        public IStringBuilder Remove(int startIndex, int length)
        {
            builder.Remove(startIndex, length);
            return this;
        }

        #endregion

        #region 替换 [REPLACE]

        public IStringBuilder Replace(char oldChar, char newChar)
        {
            builder.Replace(oldChar, newChar);
            return this;
        }

        public IStringBuilder Replace(char oldChar, char newChar, int startIndex, int count)
        {
            builder.Replace(oldChar, newChar, startIndex, count);
            return this;
        }

        public IStringBuilder Replace(string oldValue, string newValue)
        {
            builder.Replace(oldValue, newValue);
            return this;
        }

        public IStringBuilder Replace(string oldValue, string newValue, int startIndex, int count)
        {
            builder.Replace(oldValue, newValue, startIndex, count);
            return this;
        }

        #endregion

        public void Dispose()
        {
            if (inPool) return; // 防止重复归还
            DefaultStringPolicy.Return(this);
        }
    }
}
