using System;

namespace Moirai.Atropos.Diagnostics
{
    /// <summary>日志级别，数值越大越严重。</summary>
    public enum ELogLevel : byte
    {
        /// <summary>追踪级别，最详细。</summary>
        Trace = 0,

        /// <summary>调试级别。</summary>
        Debug = 1,

        /// <summary>信息级别。</summary>
        Info = 2,

        /// <summary>警告级别。</summary>
        Warning = 3,

        /// <summary>错误级别。</summary>
        Error = 4,

        /// <summary>致命级别。</summary>
        Fatal = 5,
    }

    /// <summary>一条结构化日志快照。</summary>
    public readonly struct LogEntry
    {
        /// <summary>记录 UTC 时间。</summary>
        public readonly DateTimeOffset TimestampUtc;

        /// <summary>日志级别。</summary>
        public readonly ELogLevel Level;

        /// <summary>日志消息。</summary>
        public readonly string Message;

        /// <summary>异常文本；无异常时为 <c>null</c>。</summary>
        public readonly string Exception;

        /// <summary>创建日志条目。</summary>
        public LogEntry(DateTimeOffset timestampUtc, ELogLevel level, string message, string exception)
        {
            TimestampUtc = timestampUtc;
            Level = level;
            Message = message ?? string.Empty;
            Exception = exception;
        }

        /// <inheritdoc />
        public override string ToString()
            => $"[{TimestampUtc:O}] {Level}: {Message}" + (string.IsNullOrEmpty(Exception) ? string.Empty : Environment.NewLine + Exception);
    }

    /// <summary>有界日志环形缓冲：供诊断面板 / 调试窗口读取最近 N 条日志，默认脱敏由上层负责。</summary>
    public sealed class LogRingBuffer
    {
        private readonly object _gate = new object();
        private readonly LogEntry[] _entries;
        private int _next;
        private int _count;

        /// <summary>创建环形缓冲。</summary>
        /// <param name="capacity">固定容量（正整数）。</param>
        public LogRingBuffer(int capacity = 128)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            _entries = new LogEntry[capacity];
        }

        /// <summary>固定容量。</summary>
        public int Capacity => _entries.Length;

        /// <summary>当前条目数量。</summary>
        public int Count
        {
            get
            {
                lock (_gate)
                {
                    return _count;
                }
            }
        }

        /// <summary>追加日志；达到容量后覆盖最旧条目。</summary>
        public void Add(ELogLevel level, string message, Exception exception = null)
        {
            string exceptionText = exception == null ? null : exception.ToString();
            lock (_gate)
            {
                _entries[_next] = new LogEntry(DateTimeOffset.UtcNow, level, message, exceptionText);
                _next = (_next + 1) % _entries.Length;
                if (_count < _entries.Length) _count++;
            }
        }

        /// <summary>按时间从旧到新复制当前全部条目。</summary>
        public LogEntry[] Snapshot()
        {
            lock (_gate)
            {
                var result = new LogEntry[_count];
                int start = _count == _entries.Length ? _next : 0;
                for (int i = 0; i < _count; i++)
                {
                    result[i] = _entries[(start + i) % _entries.Length];
                }
                return result;
            }
        }

        /// <summary>清空缓冲（会话重置用）。</summary>
        public void Clear()
        {
            lock (_gate)
            {
                _next = 0;
                _count = 0;
                Array.Clear(_entries, 0, _entries.Length);
            }
        }
    }
}
