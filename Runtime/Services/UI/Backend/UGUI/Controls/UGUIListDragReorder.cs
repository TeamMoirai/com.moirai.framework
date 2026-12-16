using System;
using Moirai.Atropos.UI.Contracts;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.UGUI.Controls
{
    /// <summary>
    /// UGUI 列表拖拽排序：长按进入、插入指示、边缘自动滚动与提交/回滚。
    /// </summary>
    /// <remarks>
    /// 挂在 <see cref="ScrollRect"/> 所在节点（与 ScrollRect 并列，滚动仍由 ScrollRect 处理）。 <br />
    /// 长按 <see cref="LongPressSeconds"/> 后进入拖拽：被拖条目随指针移动，插入指示器定位到目标行，
    /// 指针靠近视口上下边缘时自动滚动；松手时交 <see cref="ReorderHandler"/> 裁决，允许才发
    /// <see cref="onReorderCommitted"/>（业务据此调用 <c>ObservableList.Move</c>，只产生一次数据变更）。 <br />
    /// 取消、组件停用、窗口失活（CanvasGroup 不可交互）与 Destroy 都会结束拖拽并清理指示器。
    /// </remarks>
    [RequireComponent(typeof(ScrollRect))]
    public sealed class UGUIListDragReorder : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        /// <summary>按下后允许的位移容差（像素）；超出即视为滑动而非长按。</summary>
        private const float MOVE_TOLERANCE = 12f;

        /// <summary>目标列表（虚拟化模式才支持拖拽）。</summary>
        public UGUIListView List { get; set; }

        /// <summary>排序裁决；空值时一律允许。</summary>
        public IUIListReorderHandler ReorderHandler { get; set; }

        /// <summary>条目稳定键解析器；空值时请求携带 <c>null</c>。</summary>
        public Func<int, string> ItemIdResolver { get; set; }

        /// <summary>长按进入拖拽的秒数（unscaled）；默认 0.5。</summary>
        public float LongPressSeconds { get; set; } = 0.5f;

        /// <summary>触发自动滚动的边缘距离（像素）；默认 48。</summary>
        public float AutoScrollEdge { get; set; } = 48f;

        /// <summary>自动滚动速度（像素/秒）；默认 600。</summary>
        public float AutoScrollSpeed { get; set; } = 600f;

        /// <summary>获取是否正在拖拽。</summary>
        public bool IsDragging => _dragging;

        /// <summary>获取被拖条目索引；未拖拽为 -1。</summary>
        public int FromIndex => _fromIndex;

        /// <summary>获取当前目标索引；未拖拽为 -1。</summary>
        public int TargetIndex => _targetIndex;

        /// <summary>排序提交事件（裁决通过后触发一次；业务在此移动数据）。</summary>
        public event Action<UIListReorderRequest> onReorderCommitted;

        /// <summary>排序被取消或拒绝事件。</summary>
        public event Action onReorderCancelled;

        /// <summary>上游滚动视图。</summary>
        private ScrollRect _scrollRect;

        /// <summary>上游交互组（模态/窗口失活时取消拖拽）。</summary>
        private CanvasGroup _interactionGroup;

        /// <summary>按下时命中的条目索引；-1 表示未按下。</summary>
        private int _pressedIndex = -1;

        /// <summary>按下时刻（unscaled）。</summary>
        private float _pressTime;

        /// <summary>按下位置（屏幕）。</summary>
        private Vector2 _pressScreen;

        /// <summary>最近指针位置（屏幕）。</summary>
        private Vector2 _pointerScreen;

        /// <summary>事件相机（Overlay 为 null）。</summary>
        private Camera _pressCamera;

        /// <summary>是否正在拖拽。</summary>
        private bool _dragging;

        /// <summary>起始索引。</summary>
        private int _fromIndex = -1;

        /// <summary>目标索引。</summary>
        private int _targetIndex = -1;

        /// <summary>进入拖拽时指针的内容本地坐标（用于换算条目偏移）。</summary>
        private Vector2 _grabLocal;

        /// <summary>
        /// 初始化上游引用。
        /// </summary>
        private void Awake()
        {
            _scrollRect = GetComponent<ScrollRect>();
            _interactionGroup = GetComponentInParent<CanvasGroup>();
        }

        /// <summary>
        /// 每帧：拖拽中驱动自动滚动与目标更新；未拖拽时长按计时到点进入拖拽。
        /// </summary>
        private void Update()
        {
            if (_dragging)
            {
                if (!isActiveAndEnabled || (_interactionGroup != null && !_interactionGroup.interactable))
                {
                    CancelDrag();
                    return;
                }

                AutoScroll();
                DragTo(ToContentLocal(_pointerScreen, _pressCamera));
                return;
            }

            if (_pressedIndex >= 0 && Time.unscaledTime - _pressTime >= LongPressSeconds)
            {
                BeginDrag(_pressedIndex, ToContentLocal(_pointerScreen, _pressCamera));
            }
        }

        /// <summary>
        /// 组件停用（窗口失活/销毁）时结束拖拽。
        /// </summary>
        private void OnDisable()
        {
            if (_dragging)
            {
                CancelDrag();
            }

            _pressedIndex = -1;
        }

        /// <inheritdoc />
        public void OnPointerDown(PointerEventData eventData)
        {
            if (!isActiveAndEnabled || List == null || !List.Virtualize)
            {
                return;
            }

            var index = IndexAt(eventData.position, eventData.pressEventCamera);
            if (index < 0)
            {
                return;
            }

            _pressedIndex = index;
            _pressScreen = eventData.position;
            _pointerScreen = eventData.position;
            _pressCamera = eventData.pressEventCamera;
            _pressTime = Time.unscaledTime;
        }

        /// <inheritdoc />
        public void OnPointerUp(PointerEventData eventData)
        {
            if (_dragging)
            {
                CommitDrag();
                return;
            }

            _pressedIndex = -1;
        }

        /// <inheritdoc />
        public void OnBeginDrag(PointerEventData eventData)
        {
            _pointerScreen = eventData.position;
            _pressCamera = eventData.pressEventCamera;
            if (_dragging || _pressedIndex < 0)
            {
                return;
            }

            if ((eventData.position - _pressScreen).sqrMagnitude > MOVE_TOLERANCE * MOVE_TOLERANCE)
            {
                _pressedIndex = -1;
            }
        }

        /// <inheritdoc />
        public void OnDrag(PointerEventData eventData)
        {
            _pointerScreen = eventData.position;
            _pressCamera = eventData.pressEventCamera;
            if (_dragging)
            {
                DragTo(ToContentLocal(eventData.position, eventData.pressEventCamera));
                return;
            }

            if (_pressedIndex >= 0
                && (eventData.position - _pressScreen).sqrMagnitude > MOVE_TOLERANCE * MOVE_TOLERANCE)
            {
                _pressedIndex = -1;
            }
        }

        /// <inheritdoc />
        public void OnEndDrag(PointerEventData eventData)
        {
            if (_dragging)
            {
                CommitDrag();
            }
        }

        /// <summary>
        /// 进入拖拽：禁用上游滚动，被拖条目随指针、指示器显示在起始行。
        /// </summary>
        /// <param name="index">被拖条目索引。</param>
        /// <param name="pointerContentLocal">指针的内容本地坐标。</param>
        public void BeginDrag(int index, Vector2 pointerContentLocal)
        {
            if (List == null || _dragging || index < 0 || index >= List.ItemCount)
            {
                return;
            }

            _dragging = true;
            _pressedIndex = -1;
            _fromIndex = index;
            _targetIndex = index;
            _grabLocal = pointerContentLocal;
            if (_scrollRect == null)
            {
                _scrollRect = GetComponent<ScrollRect>();
            }

            if (_scrollRect != null)
            {
                _scrollRect.enabled = false;
            }

            List.SetItemDragOffset(index, Vector2.zero);
            List.ShowDropIndicator(index);
        }

        /// <summary>
        /// 按指针位置更新被拖条目偏移与目标索引。
        /// </summary>
        /// <param name="pointerContentLocal">指针的内容本地坐标。</param>
        public void DragTo(Vector2 pointerContentLocal)
        {
            if (!_dragging || List == null)
            {
                return;
            }

            List.SetItemDragOffset(_fromIndex, pointerContentLocal - _grabLocal);
            var index = List.IndexAtContentPoint(pointerContentLocal);
            if (index < 0)
            {
                index = pointerContentLocal.y > 0f ? 0 : Mathf.Max(0, List.ItemCount - 1);
            }

            _targetIndex = Mathf.Clamp(index, 0, Mathf.Max(0, List.ItemCount - 1));
            List.ShowDropIndicator(_targetIndex);
        }

        /// <summary>
        /// 提交拖拽：同索引直接结束；否则交裁决，允许才发提交事件。
        /// </summary>
        public void CommitDrag()
        {
            if (!_dragging)
            {
                return;
            }

            var request = new UIListReorderRequest(_fromIndex, _targetIndex,
                ItemIdResolver?.Invoke(_fromIndex));
            var allowed = request.IsMove;
            if (allowed && ReorderHandler != null)
            {
                try
                {
                    allowed = ReorderHandler.CanReorder(request);
                }
                catch (Exception)
                {
                    allowed = false;
                }
            }

            Cleanup();
            if (!request.IsMove)
            {
                return;
            }

            if (allowed)
            {
                onReorderCommitted?.Invoke(request);
            }
            else
            {
                onReorderCancelled?.Invoke();
            }
        }

        /// <summary>
        /// 取消拖拽并回滚视觉（不触发提交）。
        /// </summary>
        public void CancelDrag()
        {
            if (!_dragging)
            {
                return;
            }

            Cleanup();
            onReorderCancelled?.Invoke();
        }

        /// <summary>
        /// 清理拖拽视觉与上游滚动开关。
        /// </summary>
        private void Cleanup()
        {
            _dragging = false;
            _pressedIndex = -1;
            _fromIndex = -1;
            _targetIndex = -1;
            if (List != null)
            {
                List.ClearItemDragOffset();
                List.HideDropIndicator();
                List.RefreshVisible(true, true);
            }

            if (_scrollRect != null)
            {
                _scrollRect.enabled = true;
            }
        }

        /// <summary>
        /// 指针靠近视口上下边缘时滚动内容（仅拖拽中）。
        /// </summary>
        private void AutoScroll()
        {
            if (_scrollRect == null || List == null)
            {
                return;
            }

            var viewport = _scrollRect.viewport != null ? _scrollRect.viewport : (RectTransform)_scrollRect.transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, _pointerScreen, _pressCamera,
                    out var local))
            {
                return;
            }

            var rect = viewport.rect;
            var direction = 0f;
            if (rect.yMax - local.y < AutoScrollEdge)
            {
                direction = 1f;
            }
            else if (local.y - rect.yMin < AutoScrollEdge)
            {
                direction = -1f;
            }

            if (direction == 0f)
            {
                return;
            }

            var content = (RectTransform)List.transform;
            var max = Mathf.Max(0f, content.rect.height - rect.height);
            if (max <= 0f)
            {
                return;
            }

            var position = content.anchoredPosition;
            var next = Mathf.Clamp(position.y + direction * AutoScrollSpeed * Time.unscaledDeltaTime, -max, 0f);
            if (Mathf.Approximately(next, position.y))
            {
                return;
            }

            position.y = next;
            content.anchoredPosition = position;
            List.RefreshVisible();
        }

        /// <summary>
        /// 按屏幕位置命中条目。
        /// </summary>
        /// <param name="screen">屏幕坐标。</param>
        /// <param name="camera">事件相机。</param>
        /// <returns>条目索引；未命中为 -1。</returns>
        private int IndexAt(Vector2 screen, Camera camera)
        {
            return List != null && List.Virtualize
                ? List.IndexAtContentPoint(ToContentLocal(screen, camera))
                : -1;
        }

        /// <summary>
        /// 屏幕坐标转内容本地坐标。
        /// </summary>
        /// <param name="screen">屏幕坐标。</param>
        /// <param name="camera">事件相机。</param>
        /// <returns>内容本地坐标。</returns>
        private Vector2 ToContentLocal(Vector2 screen, Camera camera)
        {
            var content = (RectTransform)List.transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(content, screen, camera, out var local);
            return local;
        }
    }
}
