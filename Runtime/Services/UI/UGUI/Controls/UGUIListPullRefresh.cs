using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.UGUI.Controls
{
    /// <summary>
    /// UGUI 列表下拉刷新：列表顶部下拉超过阈值后请求刷新。
    /// </summary>
    /// <remarks>
    /// 挂在 <see cref="ScrollRect"/> 所在节点（与 ScrollRect 并列；先由 ScrollRect 处理普通滚动）。 <br />
    /// 仅当列表处于顶部且首次拖动方向向下时接管：禁用 ScrollRect、按 <see cref="Resistance"/> 阻尼把内容下拉，
    /// 通过 <see cref="onPullChanged"/> 向下游报告距离（视觉由业务负责，Core 不引用美术资源）；
    /// 松手时超过 <see cref="PullThreshold"/> 发 <see cref="onRefreshRequested"/> 并归位。 <br />
    /// 向其他方向拖动、组件停用与 Destroy 都会归位并交还滚动。
    /// </remarks>
    [RequireComponent(typeof(ScrollRect))]
    public sealed class UGUIListPullRefresh : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerUpHandler
    {
        /// <summary>触发刷新的下拉距离（像素）；默认 80。</summary>
        public float PullThreshold { get; set; } = 80f;

        /// <summary>最大下拉距离（像素）；默认 160。</summary>
        public float MaxPull { get; set; } = 160f;

        /// <summary>下拉阻尼系数（0-1）；默认 0.5。</summary>
        public float Resistance { get; set; } = 0.5f;

        /// <summary>获取当前下拉距离。</summary>
        public float PullDistance => _pull;

        /// <summary>获取是否正在下拉。</summary>
        public bool IsPulling => _pulling;

        /// <summary>下拉距离变化事件（归位时以 0 触发）；视觉由业务使用。</summary>
        public event Action<float> onPullChanged;

        /// <summary>超过阈值并松手时触发一次。</summary>
        public event Action onRefreshRequested;

        /// <summary>上游滚动视图。</summary>
        private ScrollRect _scrollRect;

        /// <summary>按下时列表是否在顶部（决定本次拖动是否可拉起下拉）。</summary>
        private bool _armed;

        /// <summary>是否已接管本次拖动。</summary>
        private bool _pulling;

        /// <summary>下拉距离。</summary>
        private float _pull;

        /// <summary>接管时内容的位置（归位基准）。</summary>
        private Vector2 _contentStart;

        /// <summary>
        /// 初始化上游引用。
        /// </summary>
        private void Awake()
        {
            _scrollRect = GetComponent<ScrollRect>();
        }

        /// <summary>
        /// 组件停用时归位（窗口失活/销毁）。
        /// </summary>
        private void OnDisable()
        {
            Cancel();
        }

        /// <inheritdoc />
        public void OnBeginDrag(PointerEventData eventData)
        {
            _armed = IsAtTop();
        }

        /// <inheritdoc />
        public void OnDrag(PointerEventData eventData)
        {
            if (!_armed && !_pulling)
            {
                return;
            }

            if (!_pulling)
            {
                if (eventData.delta.y < 0f)
                {
                    _armed = false;
                    return;
                }

                if (eventData.delta.y <= 0f || !IsAtTop())
                {
                    return;
                }

                BeginPull();
            }

            Accumulate(eventData.delta.y);
        }

        /// <inheritdoc />
        public void OnEndDrag(PointerEventData eventData)
        {
            Release();
        }

        /// <inheritdoc />
        public void OnPointerUp(PointerEventData eventData)
        {
            if (_pulling)
            {
                Release();
            }
        }

        /// <summary>
        /// 开始接管下拉：禁用 ScrollRect 并记录归位基准。
        /// </summary>
        public void BeginPull()
        {
            if (_pulling)
            {
                return;
            }

            if (_scrollRect == null)
            {
                _scrollRect = GetComponent<ScrollRect>();
            }

            var content = _scrollRect != null ? _scrollRect.content : null;
            if (content == null)
            {
                return;
            }

            _pulling = true;
            _armed = true;
            _pull = 0f;
            _contentStart = content.anchoredPosition;
            if (_scrollRect != null)
            {
                _scrollRect.enabled = false;
            }
        }

        /// <summary>
        /// 累加下拉距离（阻尼后钳制到上限）并应用视觉位移。
        /// </summary>
        /// <param name="deltaY">本次拖动纵向增量（像素，向下为正）。</param>
        public void Accumulate(float deltaY)
        {
            if (!_pulling)
            {
                return;
            }

            _pull = Mathf.Clamp(_pull + deltaY * Mathf.Clamp01(Resistance), 0f, MaxPull);
            ApplyOffset();
        }

        /// <summary>
        /// 松手：超过阈值触发刷新事件并归位。
        /// </summary>
        /// <returns>是否触发了刷新。</returns>
        public bool Release()
        {
            _armed = false;
            if (!_pulling)
            {
                return false;
            }

            var trigger = PullThreshold > 0f && _pull >= PullThreshold;
            ResetOffset();
            if (trigger)
            {
                onRefreshRequested?.Invoke();
            }

            return trigger;
        }

        /// <summary>
        /// 取消下拉并归位（不触发刷新）。
        /// </summary>
        public void Cancel()
        {
            if (!_pulling)
            {
                _armed = false;
                return;
            }

            ResetOffset();
        }

        /// <summary>
        /// 把下拉距离写回内容位置。
        /// </summary>
        private void ApplyOffset()
        {
            var content = _scrollRect != null ? _scrollRect.content : null;
            if (content == null)
            {
                return;
            }

            content.anchoredPosition = new Vector2(content.anchoredPosition.x, _contentStart.y + _pull);
            onPullChanged?.Invoke(_pull);
        }

        /// <summary>
        /// 归位并交还滚动。
        /// </summary>
        private void ResetOffset()
        {
            var content = _scrollRect != null ? _scrollRect.content : null;
            if (content != null)
            {
                content.anchoredPosition = new Vector2(content.anchoredPosition.x, _contentStart.y);
            }

            _pull = 0f;
            _pulling = false;
            _armed = false;
            onPullChanged?.Invoke(0f);
            if (_scrollRect != null)
            {
                _scrollRect.enabled = true;
            }
        }

        /// <summary>
        /// 判断列表是否在顶部。
        /// </summary>
        /// <returns>在顶为真。</returns>
        private bool IsAtTop()
        {
            var content = _scrollRect != null ? _scrollRect.content : null;
            return content != null && content.anchoredPosition.y <= 0.5f;
        }
    }
}
