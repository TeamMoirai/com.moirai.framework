using System;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 诊断事件类型：窗口开/关、开窗失败、钩子失败与转场超时。
    /// </summary>
    public enum EUIDiagnosticEventKind : byte
    {
        /// <summary>窗口成功开启。</summary>
        Opened = 0,

        /// <summary>窗口关闭（含停放与销毁）。</summary>
        Closed = 1,

        /// <summary>开窗失败（结构化错误码见 <see cref="UIDiagnosticEvent.ErrorCode"/>）。</summary>
        OpenFailed = 2,

        /// <summary>生命周期钩子抛出（已吞并计数）。</summary>
        HookFailed = 3,

        /// <summary>开/关转场超时并 Snap。</summary>
        TransitionTimeout = 4
    }

    /// <summary>
    /// 诊断事件：类型、窗口标识、错误码与递增序号（仅开发构建保留）。
    /// </summary>
    public readonly struct UIDiagnosticEvent
    {
        /// <summary>
        /// 构造诊断事件。
        /// </summary>
        /// <param name="kind">事件类型。</param>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="errorCode">错误码；无错误为 <see cref="EUIErrorCode.None"/>。</param>
        /// <param name="sequence">递增序号。</param>
        public UIDiagnosticEvent(EUIDiagnosticEventKind kind, string windowId, EUIErrorCode errorCode, int sequence)
        {
            Kind = kind;
            WindowId = windowId;
            ErrorCode = errorCode;
            Sequence = sequence;
        }

        /// <summary>获取事件类型。</summary>
        public EUIDiagnosticEventKind Kind { get; }

        /// <summary>获取窗口标识。</summary>
        public string WindowId { get; }

        /// <summary>获取错误码。</summary>
        public EUIErrorCode ErrorCode { get; }

        /// <summary>获取递增序号（越大越新）。</summary>
        public int Sequence { get; }
    }

    /// <summary>
    /// UI 诊断快照：开窗/关窗/失败计数、最近错误与有界事件环。
    /// </summary>
    /// <remarks>
    /// 计数与最近错误在发布构建保留；事件环只在编辑器与开发构建保留，发布构建不做逐窗口字符串拼接与持续分配。
    /// </remarks>
    public sealed class UIDiagnostics
    {
        /// <summary>事件环保留容量（仅开发构建）。</summary>
        public const int EVENT_CAPACITY = 32;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>事件环缓冲。</summary>
        private readonly UIDiagnosticEvent[] _events = new UIDiagnosticEvent[EVENT_CAPACITY];

        /// <summary>事件环已写入数量（上限为容量）。</summary>
        private int _eventCount;

        /// <summary>事件环下一个写入位置。</summary>
        private int _eventHead;

        /// <summary>事件序号。</summary>
        private int _eventSequence;
#endif

        /// <summary>获取累计成功开窗数。</summary>
        public int OpenWindowCount { get; private set; }

        /// <summary>获取累计关窗数。</summary>
        public int CloseWindowCount { get; private set; }

        /// <summary>获取累计开窗失败数。</summary>
        public int OpenFailureCount { get; private set; }

        /// <summary>获取累计窗口生命周期钩子失败数。</summary>
        public int HookFailureCount { get; private set; }

        /// <summary>获取累计转场超时（超时 Snap）数。</summary>
        public int TransitionTimeoutCount { get; private set; }

        /// <summary>获取最近一次开窗失败的错误码；无失败为 <see cref="EUIErrorCode.None"/>。</summary>
        public EUIErrorCode LastErrorCode { get; private set; }

        /// <summary>获取最近一次开窗失败的窗口标识；无失败为 <c>null</c>。</summary>
        public string LastErrorWindowId { get; private set; }

        /// <summary>获取保留的诊断事件数量（发布构建恒为 0）。</summary>
        public int RecentEventCount
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return _eventCount;
#else
                return 0;
#endif
            }
        }

        /// <summary>
        /// 取第 n 条最近事件（0 为最新）。
        /// </summary>
        /// <param name="index">相对最新事件的偏移。</param>
        /// <param name="ev">事件。</param>
        /// <returns>命中为真；越界或发布构建为假。</returns>
        public bool TryGetRecentEvent(int index, out UIDiagnosticEvent ev)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (index < 0 || index >= _eventCount)
            {
                ev = default;
                return false;
            }

            var position = (_eventHead - 1 - index + EVENT_CAPACITY * 2) % EVENT_CAPACITY;
            ev = _events[position];
            return true;
#else
            ev = default;
            return false;
#endif
        }

        /// <summary>
        /// 复制最近事件（新事件在前）；发布构建为空数组。
        /// </summary>
        /// <returns>事件数组。</returns>
        public UIDiagnosticEvent[] CaptureRecentEvents()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_eventCount == 0)
            {
                return Array.Empty<UIDiagnosticEvent>();
            }

            var result = new UIDiagnosticEvent[_eventCount];
            for (var i = 0; i < _eventCount; i++)
            {
                TryGetRecentEvent(i, out result[i]);
            }

            return result;
#else
            return Array.Empty<UIDiagnosticEvent>();
#endif
        }

        /// <summary>
        /// 记录一次成功开窗。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        internal void OnWindowOpened(string windowId)
        {
            OpenWindowCount++;
            Record(EUIDiagnosticEventKind.Opened, windowId, EUIErrorCode.None);
        }

        /// <summary>
        /// 记录一次关窗。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        internal void OnWindowClosed(string windowId)
        {
            CloseWindowCount++;
            Record(EUIDiagnosticEventKind.Closed, windowId, EUIErrorCode.None);
        }

        /// <summary>
        /// 记录一次开窗失败，并更新最近错误。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="errorCode">失败错误码。</param>
        internal void OnWindowOpenFailed(string windowId, EUIErrorCode errorCode)
        {
            OpenFailureCount++;
            LastErrorCode = errorCode;
            LastErrorWindowId = windowId;
            Record(EUIDiagnosticEventKind.OpenFailed, windowId, errorCode);
        }

        /// <summary>
        /// 记录一次生命周期钩子失败。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        internal void OnWindowHookFailed(string windowId)
        {
            HookFailureCount++;
            Record(EUIDiagnosticEventKind.HookFailed, windowId, EUIErrorCode.None);
        }

        /// <summary>
        /// 记录一次转场超时（超时 Snap）。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        internal void OnTransitionTimeout(string windowId)
        {
            TransitionTimeoutCount++;
            Record(EUIDiagnosticEventKind.TransitionTimeout, windowId, EUIErrorCode.None);
        }

        /// <summary>
        /// 写入事件环（仅开发构建）。
        /// </summary>
        /// <param name="kind">事件类型。</param>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="errorCode">错误码。</param>
        private void Record(EUIDiagnosticEventKind kind, string windowId, EUIErrorCode errorCode)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _events[_eventHead] = new UIDiagnosticEvent(kind, windowId, errorCode, ++_eventSequence);
            _eventHead = (_eventHead + 1) % EVENT_CAPACITY;
            if (_eventCount < EVENT_CAPACITY)
            {
                _eventCount++;
            }
#endif
        }
    }
}
