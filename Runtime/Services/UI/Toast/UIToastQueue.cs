using System;
using System.Collections.Generic;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Toast
{
    /// <summary>
    /// Toast 调度核心（内部纯逻辑）：合并、同屏上限、优先级挤占、到期结算与 DismissAll。
    /// </summary>
    /// <remarks>
    /// 时间基准为调用方注入的 realElapseSeconds 增量（暂停冻结 = 传入 0）； <br />
    /// 结构变化经 <see cref="IUIToastSink"/> 通知（上屏/收起/刷新），不依赖真实时钟与展示器实现。
    /// </remarks>
    internal sealed class UIToastQueue
    {
        /// <summary>在屏 Toast。</summary>
        private readonly List<ActiveToast> _active = new List<ActiveToast>(8);

        /// <summary>等位 Toast（同屏满且无优先级挤占空间时排队，FIFO 提升）。</summary>
        private readonly Queue<UIToastRequest> _waiting = new Queue<UIToastRequest>(8);

        /// <summary>结构变化通知。</summary>
        private readonly IUIToastSink _sink;

        /// <summary>同屏上限。</summary>
        private readonly int _maxOnScreen;

        /// <summary>默认时长（请求不大于 0 时取用）。</summary>
        private readonly float _defaultDuration;

        private int _nextId;

        /// <summary>获取在屏数量。</summary>
        public int ActiveCount => _active.Count;

        /// <summary>
        /// 构造 Toast 调度核心。
        /// </summary>
        /// <param name="sink">结构变化通知。</param>
        /// <param name="maxOnScreen">同屏上限；不小于 1。</param>
        /// <param name="defaultDuration">默认时长（unscaled 秒）。</param>
        public UIToastQueue(IUIToastSink sink, int maxOnScreen, float defaultDuration)
        {
            _sink = sink ?? throw new ArgumentNullException(nameof(sink));
            _maxOnScreen = maxOnScreen < 1 ? 1 : maxOnScreen;
            _defaultDuration = defaultDuration;
        }

        /// <summary>
        /// 展示/合并一个 Toast：同 Key 刷新、有空位上屏、满则按优先级挤占或排队。
        /// </summary>
        /// <param name="request">Toast 请求。</param>
        public void Enqueue(UIToastRequest request)
        {
            if (request == null || _isCleared)
            {
                return;
            }

            var duration = request.Duration > 0f ? request.Duration : _defaultDuration;

            // 同 Key 合并：刷新文案与时长，结构不变（按 Id 刷新展示）。
            if (!string.IsNullOrEmpty(request.Key))
            {
                for (var i = 0; i < _active.Count; i++)
                {
                    if (!string.Equals(_active[i].Key, request.Key, StringComparison.Ordinal)
                        || _active[i].Layer != request.Layer)
                    {
                        continue;
                    }

                    var refreshed = _active[i].WithRefresh(request.Text, duration);
                    _active[i] = refreshed;
                    _sink.OnShown(refreshed.ToVisual());
                    return;
                }
            }

            if (_active.Count < _maxOnScreen)
            {
                Activate(request, duration);
                return;
            }

            // 同屏满：优先级挤占（挤占优先级最低且低于新请求者）。
            var lowestIndex = -1;
            var lowestPriority = int.MaxValue;
            for (var i = 0; i < _active.Count; i++)
            {
                if (_active[i].Priority < lowestPriority)
                {
                    lowestPriority = _active[i].Priority;
                    lowestIndex = i;
                }
            }

            if (lowestIndex >= 0 && lowestPriority < request.Priority)
            {
                var evicted = _active[lowestIndex];
                _active.RemoveAt(lowestIndex);
                _sink.OnDismissed(evicted.Id);
                Activate(request, duration);
                return;
            }

            // 无挤占空间：排队等位。
            _waiting.Enqueue(request);
        }

        /// <summary>
        /// 推进计时并结算到期；到期后从等位提升补位。
        /// </summary>
        /// <param name="realElapseSeconds">真实秒增量（暂停冻结由调用方传 0）。</param>
        public void Tick(float realElapseSeconds)
        {
            for (var i = _active.Count - 1; i >= 0; i--)
            {
                var toast = _active[i];
                toast = toast.WithRemaining(toast.Remaining - realElapseSeconds);
                if (toast.Remaining > 0f)
                {
                    _active[i] = toast;
                    continue;
                }

                _active.RemoveAt(i);
                _sink.OnDismissed(toast.Id);
            }

            while (_active.Count < _maxOnScreen && _waiting.Count > 0)
            {
                var request = _waiting.Dequeue();
                Activate(request, request.Duration > 0f ? request.Duration : _defaultDuration);
            }
        }

        /// <summary>
        /// 按作用域清理。
        /// </summary>
        /// <param name="scope">作用域。</param>
        /// <param name="owner">Owner（Owner 作用域）。</param>
        /// <param name="layer">层级（Layer 作用域）。</param>
        public void Dismiss(EUIToastDismissScope scope, object owner, EUILayer layer)
        {
            for (var i = _active.Count - 1; i >= 0; i--)
            {
                if (!Matches(_active[i], scope, owner, layer))
                {
                    continue;
                }

                var toast = _active[i];
                _active.RemoveAt(i);
                _sink.OnDismissed(toast.Id);
            }

            _waiting.Clear();
        }

        /// <summary>
        /// 清空当前全部在屏与等位 Toast；服务仍可接受新展示（主场景切换/低内存走此路径）。
        /// </summary>
        public void ClearAll()
        {
            for (var i = _active.Count - 1; i >= 0; i--)
            {
                _sink.OnDismissed(_active[i].Id);
            }

            _active.Clear();
            _waiting.Clear();
        }

        /// <summary>
        /// 关停：清空全部并永久拒绝新展示。
        /// </summary>
        public void Shutdown()
        {
            ClearAll();
            _isCleared = true;
        }

        private bool _isCleared;

        /// <summary>
        /// 上屏一个新 Toast。
        /// </summary>
        /// <param name="request">请求。</param>
        /// <param name="duration">时长。</param>
        private void Activate(UIToastRequest request, float duration)
        {
            var toast = new ActiveToast(++_nextId, request.Key, request.Text, request.Layer,
                request.Priority, request.Owner, duration);
            _active.Add(toast);
            _sink.OnShown(toast.ToVisual());
        }

        /// <summary>
        /// 判断在屏 Toast 是否命中作用域。
        /// </summary>
        /// <param name="toast">在屏 Toast。</param>
        /// <param name="scope">作用域。</param>
        /// <param name="owner">Owner。</param>
        /// <param name="layer">层级。</param>
        /// <returns>命中为真。</returns>
        private static bool Matches(ActiveToast toast, EUIToastDismissScope scope, object owner, EUILayer layer)
        {
            switch (scope)
            {
                case EUIToastDismissScope.Layer:
                    return toast.Layer == layer;
                case EUIToastDismissScope.Owner:
                    return ReferenceEquals(toast.Owner, owner);
                default:
                    return true;
            }
        }

        /// <summary>
        /// 在屏 Toast（结构体值语义，写回需整体替换）。
        /// </summary>
        private struct ActiveToast
        {
            public readonly int Id;
            public readonly string Key;
            public readonly EUILayer Layer;
            public readonly int Priority;
            public readonly object Owner;
            public string Text;
            public float Remaining;

            public ActiveToast(int id, string key, string text, EUILayer layer, int priority,
                object owner, float remaining)
            {
                Id = id;
                Key = key;
                Text = text;
                Layer = layer;
                Priority = priority;
                Owner = owner;
                Remaining = remaining;
            }

            public ActiveToast WithRefresh(string text, float duration)
            {
                var copy = this;
                copy.Text = text;
                copy.Remaining = duration;
                return copy;
            }

            public ActiveToast WithRemaining(float remaining)
            {
                var copy = this;
                copy.Remaining = remaining;
                return copy;
            }

            public UIToastVisual ToVisual()
            {
                return new UIToastVisual(Id, Key, Text, Layer, Remaining);
            }
        }

        /// <summary>
        /// Toast 结构变化通知（服务映射到展示器）。
        /// </summary>
        public interface IUIToastSink
        {
            /// <summary>
            /// 上屏或刷新一个 Toast。
            /// </summary>
            /// <param name="toast">上屏载荷。</param>
            void OnShown(UIToastVisual toast);

            /// <summary>
            /// 收起一个 Toast。
            /// </summary>
            /// <param name="toastId">Toast 句柄。</param>
            void OnDismissed(int toastId);
        }
    }
}
