using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Moirai.Atropos.ObjectPool;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Lists;
using UnityEngine;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.UGUI.Controls
{
    /// <summary>
    /// UGUI 列表控件：兼容旧“数量水位 + 占位项”语义，并提供多模板、网格、回收与虚拟化模式。
    /// </summary>
    /// <remarks>
    /// <see cref="Virtualize"/> 为假时保持旧行为：按 <see cref="ItemFactory"/> 顺序补建并激活前 N 项。 <br />
    /// 为真时按固定单元格（<see cref="ItemSize"/> + <see cref="Spacing"/>）与列数计算可见区间，只保留可见项实例；
    /// 模板按 <see cref="TemplateSelector"/> 选择，注册对象池来源且设置 <see cref="ObjectPool"/> 时优先走池，否则用本地回收栈。
    /// 虚拟化假设内容节点锚点左上（anchorMin/Max = (0,1)、pivot = (0,1)）且不挂 LayoutGroup/ContentSizeFitter。
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class UGUIListView : MonoBehaviour, IListView, IUIListViewVirtualization
    {
        /// <summary>旧模式下的占位项池。</summary>
        private readonly List<Transform> _items = new List<Transform>(16);

        /// <summary>可见区刷新时收集过期索引的复用缓冲（LateUpdate 热路径零分配）。</summary>
        private readonly List<int> _staleScratch = new List<int>(16);

        /// <summary>虚拟化模式下当前激活的索引 → 实例。</summary>
        private readonly Dictionary<int, RectTransform> _active = new Dictionary<int, RectTransform>(32);

        /// <summary>当前激活索引对应的模板标识（模板切换时据此重建）。</summary>
        private readonly Dictionary<int, string> _activeTemplates = new Dictionary<int, string>(32);

        /// <summary>模板工厂表。</summary>
        private readonly Dictionary<string, Func<RectTransform>> _templates =
            new Dictionary<string, Func<RectTransform>>(StringComparer.Ordinal);

        /// <summary>模板池来源表。</summary>
        private readonly Dictionary<string, ObjectPoolSource> _pooledTemplates =
            new Dictionary<string, ObjectPoolSource>(StringComparer.Ordinal);

        /// <summary>本地回收栈（未接对象池服务时使用）。</summary>
        private readonly Dictionary<string, Stack<RectTransform>> _free =
            new Dictionary<string, Stack<RectTransform>>(StringComparer.Ordinal);

        /// <summary>状态 → 状态视图。</summary>
        private readonly Dictionary<EUIListState, GameObject> _stateViews = new Dictionary<EUIListState, GameObject>();

        /// <summary>虚拟化总条数。</summary>
        private int _count;

        /// <summary>最近一次可见区间起点（行）。</summary>
        private int _lastFirstRow = -1;

        /// <summary>最近一次可见区间终点（行）。</summary>
        private int _lastLastRow = -1;

        /// <summary>行前缀偏移表（容量按行数增长；有效长度 = <see cref="_layoutRows"/> + 1）。</summary>
        private float[] _rowOffsets = System.Array.Empty<float>();

        /// <summary>当前偏移表有效行数；容量可大于行数，避免逐条追加时重复分配。</summary>
        private int _layoutRows;

        /// <summary>布局参数是否已变化（行高/列数/数量）。</summary>
        private bool _layoutDirty = true;

        /// <summary>上次构建偏移表的行数。</summary>
        private int _layoutCount = -1;

        /// <summary>上次构建偏移表的列数。</summary>
        private int _layoutColumns = -1;

        /// <summary>上次构建偏移表的单元格尺寸。</summary>
        private Vector2 _layoutItemSize;

        /// <summary>上次构建偏移表的间距。</summary>
        private Vector2 _layoutSpacing;

        /// <summary>上次构建偏移表的行高提供器。</summary>
        private Func<int, float> _layoutProvider;

        /// <summary>是否已就“接近末尾”触发过加载更多（数据追加后重新武装）。</summary>
        private bool _loadMoreNotified;

        /// <summary>拖拽中的条目索引；-1 表示无。</summary>
        private int _dragIndex = -1;

        /// <summary>拖拽条目相对布局位置的偏移。</summary>
        private Vector2 _dragOffset;

        /// <summary>缓存的自持 RectTransform。</summary>
        private RectTransform _rect;

        /// <summary>缓存的上游滚动视图。</summary>
        private ScrollRect _scrollRect;

        /// <summary>获取或设置项容器工厂（旧模式与虚拟化模板缺省回退共用）。</summary>
        public Func<int, RectTransform> ItemFactory { get; set; }

        /// <summary>获取或设置项转场钩子：入参为项索引与变更类型。</summary>
        public Action<int, ECollectionChangeType> ItemTransition { get; set; }

        /// <summary>获取或设置是否启用虚拟化模式；默认假（保持旧水位语义）。</summary>
        public bool Virtualize { get; set; }

        /// <summary>获取或设置网格列数；默认 1（单列）。</summary>
        public int Columns { get; set; } = 1;

        /// <summary>获取或设置单元格尺寸（虚拟化模式）。</summary>
        public Vector2 ItemSize { get; set; } = new Vector2(100f, 100f);

        /// <summary>获取或设置按行取行高的提供器（仅单列生效）；空值用 <see cref="ItemSize"/> 的高度。</summary>
        /// <remarks>多列网格行高必须一致，忽略本提供器。
        /// </remarks>
        public Func<int, float> ItemHeightProvider { get; set; }

        /// <summary>获取或设置单元格间距（虚拟化模式）。</summary>
        public Vector2 Spacing { get; set; }

        /// <summary>获取或设置可见高度覆盖；大于 0 时优先于 ScrollRect 视口，测试与无滚动视图场景使用。</summary>
        public float ViewportHeight { get; set; } = -1f;

        /// <summary>获取或设置条目绑定回调：索引与实例（已激活、已定位、已选模板）。</summary>
        public Action<int, RectTransform> ItemBinder { get; set; }

        /// <summary>获取或设置拖拽插入指示器（可选；由业务提供，列表只负责定位与显隐）。</summary>
        public RectTransform DropIndicator { get; set; }

        /// <summary>获取或设置底部预取行数阈值：可见末行进入末尾该行数范围内时触发一次 <see cref="onLoadMoreRequested"/>。</summary>
        /// <remarks>默认 2 行；负值按 0 处理。
        /// </remarks>
        public int PrefetchRowThreshold { get; set; } = 2;

        /// <summary>可见区间进入末尾预取范围时触发（未接近末尾后重新武装，每次进入只触发一次）。</summary>
        /// <remarks>无滚动视口（<see cref="ViewportHeight"/> 与上游 ScrollRect 都取不到高度）时不触发。
        /// </remarks>
        public event Action onLoadMoreRequested;

        /// <summary>获取或设置模板选择器：按索引返回模板标识；空值用默认模板。</summary>
        public Func<int, string> TemplateSelector { get; set; }

        /// <summary>获取或设置对象池服务；仅对以池来源注册的模板生效。</summary>
        public IObjectPoolService ObjectPool { get; set; }

        /// <summary>获取当前列表状态（由 <see cref="SetState"/> 写入）。</summary>
        public EUIListState State { get; private set; }

        /// <summary>获取当前项数量。</summary>
        public int ItemCount
        {
            get
            {
                if (Virtualize)
                {
                    return _count;
                }

                var count = 0;
                for (var i = 0; i < _items.Count; i++)
                {
                    if (_items[i] != null && _items[i].gameObject.activeSelf)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>获取虚拟化模式下当前激活的实例数量（诊断与测试用）。</summary>
        public int ActiveItemCount => _active.Count;

        /// <summary>
        /// 设置项数量水位：旧模式按需补建并激活；虚拟化模式更新总条数并刷新可见区间。
        /// </summary>
        /// <param name="count">目标项数量。</param>
        public void SetItemCount(int count)
        {
            if (count < 0)
            {
                count = 0;
            }

            if (Virtualize)
            {
                var countChanged = _count != count;
                _count = count;
                // 固定行高且数量不变时布局不变；可变行高需重算（同数量替换也会改变行高）。
                var layoutMayHaveChanged = countChanged || (Columns <= 1 && ItemHeightProvider != null);
                if (layoutMayHaveChanged)
                {
                    _layoutDirty = true;
                    UpdateContentSize();
                }

                // 结构变更可能让同索引含义变化，可见项必须重绑；行偏移表按容量复用。
                RefreshVisible(true, true);
                return;
            }

            while (_items.Count < count)
            {
                var index = _items.Count;
                var item = ItemFactory != null ? ItemFactory(index) : CreatePlaceholder(index);
                if (item == null)
                {
                    item = CreatePlaceholder(index);
                }

                item.SetParent(transform, false);
                _items.Add(item);
            }

            for (var i = 0; i < _items.Count; i++)
            {
                if (_items[i] != null)
                {
                    _items[i].gameObject.SetActive(i < count);
                }
            }
        }

        /// <summary>
        /// 增量落地一次集合变更：虚拟化模式按新数量刷新可见区间，旧模式沿用增量语义。
        /// </summary>
        /// <param name="changeType">变更类型。</param>
        /// <param name="index">变更索引（Add/Move 的目标索引）。</param>
        /// <param name="newCount">变更后项数量。</param>
        public void ApplyIncremental(ECollectionChangeType changeType, int index, int newCount)
        {
            if (Virtualize)
            {
                SetItemCount(newCount);
                if (index >= 0 && index < _count)
                {
                    ItemTransition?.Invoke(index, changeType);
                }

                return;
            }

            switch (changeType)
            {
                case ECollectionChangeType.Clear:
                    SetItemCount(0);
                    break;
                case ECollectionChangeType.Add:
                    SetItemCount(newCount);
                    if (index >= 0 && index < _items.Count)
                    {
                        ItemTransition?.Invoke(index, changeType);
                    }

                    break;
                case ECollectionChangeType.Remove:
                    if (index >= 0 && index < _items.Count)
                    {
                        ItemTransition?.Invoke(index, changeType);
                    }

                    SetItemCount(newCount);
                    break;
                case ECollectionChangeType.Replace:
                case ECollectionChangeType.Move:
                    SetItemCount(newCount);
                    if (index >= 0 && index < _items.Count)
                    {
                        ItemTransition?.Invoke(index, changeType);
                    }

                    break;
            }
        }

        /// <summary>
        /// 注册模板工厂：虚拟化模式下按模板标识取实例；未注册时回退 <see cref="ItemFactory"/> 或占位项。
        /// </summary>
        /// <param name="templateId">模板标识。</param>
        /// <param name="factory">实例工厂。</param>
        public void RegisterTemplate(string templateId, Func<RectTransform> factory)
        {
            if (string.IsNullOrEmpty(templateId))
            {
                throw new UIException(EUIErrorCode.InvalidRequest, "UGUILIST: 模板标识为空。");
            }

            _templates[templateId] = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        /// <summary>
        /// 注册模板池来源：配合 <see cref="ObjectPool"/> 使用，按模板标识分桶取还。
        /// </summary>
        /// <param name="templateId">模板标识。</param>
        /// <param name="source">对象池来源。</param>
        public void RegisterTemplate(string templateId, ObjectPoolSource source)
        {
            if (string.IsNullOrEmpty(templateId))
            {
                throw new UIException(EUIErrorCode.InvalidRequest, "UGUILIST: 模板标识为空。");
            }

            if (!source.IsValid)
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UGUILIST: 模板 '{templateId}' 的池来源无效。");
            }

            _pooledTemplates[templateId] = source;
        }

        /// <summary>
        /// 清空模板注册（不销毁已激活实例）。
        /// </summary>
        public void ClearTemplates()
        {
            _templates.Clear();
            _pooledTemplates.Clear();
        }

        /// <summary>
        /// 登记状态视图：切换到对应状态时激活，其余状态视图停用。
        /// </summary>
        /// <param name="state">状态。</param>
        /// <param name="view">状态视图根节点。</param>
        public void SetStateView(EUIListState state, GameObject view)
        {
            if (view == null)
            {
                _stateViews.Remove(state);
                return;
            }

            _stateViews[state] = view;
            view.SetActive(false);
        }

        /// <summary>
        /// 切换列表状态视图。
        /// </summary>
        /// <param name="state">目标状态。</param>
        public void SetState(EUIListState state)
        {
            State = state;
            foreach (var pair in _stateViews)
            {
                if (pair.Value != null)
                {
                    pair.Value.SetActive(pair.Key == state);
                }
            }
        }

        /// <summary>
        /// 接口口径：force 只强制重排，不隐式重绑；需要重绑请用两参重载。
        /// </summary>
        /// <param name="force">是否强制重排当前可见项。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUIListViewVirtualization.RefreshVisible(bool force) => RefreshVisible(force, false);

        /// <summary>
        /// 刷新可见区间：计算起止行，回收离开区间的实例并为新索引取实例、定位、绑定。
        /// </summary>
        /// <param name="force">无滚动变化是否也重排当前可见项。</param>
        /// <param name="rebindExisting">是否重绑已在区间内的项；结构变更（插入/删除/Reset）为真，纯滚动为假。</param>
        public void RefreshVisible(bool force = false, bool rebindExisting = false)
        {
            if (!Virtualize)
            {
                return;
            }

            var count = _count;
            if (count == 0)
            {
                ReleaseAll();
                _lastFirstRow = -1;
                _lastLastRow = -1;
                _loadMoreNotified = false;
                return;
            }

            var columns = Columns < 1 ? 1 : Columns;
            EnsureLayout();
            var rows = _layoutRows;
            var viewport = ResolveViewportHeight();
            var offset = ResolveScrollOffset();
            var firstRow = 0;
            var lastRow = rows - 1;
            if (viewport > 0f && rows > 0)
            {
                // 上下各预留一行，减少快速滚动时的取还抖动。
                firstRow = Mathf.Max(0, FindRowAtOrBefore(offset) - 1);
                lastRow = Mathf.Min(rows - 1, FindRowAtOrAfter(offset + viewport) + 1);
            }

            var notifyLoadMore = UpdateLoadMoreSignal(viewport, lastRow, rows);
            if (!force && firstRow == _lastFirstRow && lastRow == _lastLastRow)
            {
                if (notifyLoadMore)
                {
                    onLoadMoreRequested?.Invoke();
                }

                return;
            }

            _lastFirstRow = firstRow;
            _lastLastRow = lastRow;

            var firstIndex = firstRow * columns;
            var lastIndex = Mathf.Min(count - 1, (lastRow + 1) * columns - 1);
            var stale = _staleScratch;
            stale.Clear();
            foreach (var pair in _active)
            {
                if (pair.Key < firstIndex || pair.Key > lastIndex)
                {
                    stale.Add(pair.Key);
                }
            }

            for (var i = 0; i < stale.Count; i++)
            {
                Release(stale[i]);
            }
            stale.Clear();

            for (var index = firstIndex; index <= lastIndex; index++)
            {
                var templateId = ResolveTemplateId(index);
                if (_active.TryGetValue(index, out var existing))
                {
                    if (_activeTemplates.TryGetValue(index, out var boundTemplate)
                        && !string.Equals(boundTemplate, templateId, StringComparison.Ordinal))
                    {
                        Release(index);
                    }
                    else
                    {
                        Position(index, existing);
                        if (rebindExisting)
                        {
                            ItemBinder?.Invoke(index, existing);
                        }

                        continue;
                    }
                }

                var item = Rent(templateId, index);
                item.SetParent(transform, false);
                item.gameObject.SetActive(true);
                _active[index] = item;
                _activeTemplates[index] = templateId;
                Position(index, item);
                ItemBinder?.Invoke(index, item);
            }

            if (notifyLoadMore)
            {
                onLoadMoreRequested?.Invoke();
            }
        }

        /// <summary>
        /// 按当前单元格/列数重算内容高度并强制刷新可见区间。
        /// </summary>
        public void Relayout()
        {
            if (!Virtualize)
            {
                return;
            }

            _layoutDirty = true;
            UpdateContentSize();
            _lastFirstRow = -1;
            _lastLastRow = -1;
            // 布局变化只需重排，不重绑：索引与数据未变。
            RefreshVisible(true, false);
        }

        /// <summary>
        /// 取指定索引的项容器变换（虚拟化模式下仅返回当前激活实例）。
        /// </summary>
        /// <param name="index">项索引。</param>
        /// <returns>项容器变换；未激活或越界为 <c>null</c>。</returns>
        public object GetItemRoot(int index)
        {
            if (Virtualize)
            {
                return _active.TryGetValue(index, out var item) ? item : null;
            }

            if (index < 0 || index >= _items.Count || _items[index] == null)
            {
                return null;
            }

            return _items[index];
        }

        /// <summary>
        /// 初始化缓存引用并在每帧检测滚动变化。
        /// </summary>
        private void Awake()
        {
            _rect = transform as RectTransform;
            _scrollRect = GetComponentInParent<ScrollRect>();
        }

        /// <summary>
        /// 滚动位置或视口变化时刷新可见区间（仅虚拟化模式）。
        /// </summary>
        private void LateUpdate()
        {
            if (Virtualize && _scrollRect != null)
            {
                RefreshVisible();
            }
        }

        /// <summary>
        /// 销毁时回收全部实例，避免本地回收栈泄漏。
        /// </summary>
        private void OnDestroy()
        {
            // 回收栈中的实例都是本节点的子物体，随本节点一起销毁，不在这里重复销毁。
            ReleaseAll();
            _free.Clear();
        }

        /// <summary>
        /// 按索引解析模板标识。
        /// </summary>
        /// <param name="index">条目索引。</param>
        /// <returns>模板标识。</returns>
        private string ResolveTemplateId(int index)
        {
            var templateId = TemplateSelector?.Invoke(index);
            return string.IsNullOrEmpty(templateId) ? UIListDefaults.DEFAULT_TEMPLATE_ID : templateId;
        }

        /// <summary>
        /// 取一个指定模板的实例：对象池 → 本地回收栈 → 模板工厂 → 旧工厂/占位项。
        /// </summary>
        /// <param name="templateId">模板标识。</param>
        /// <returns>实例。</returns>
        private RectTransform Rent(string templateId, int index)
        {
            if (ObjectPool != null && _pooledTemplates.TryGetValue(templateId, out var source))
            {
                return ObjectPool.Spawn<RectTransform>(source, transform);
            }

            if (_free.TryGetValue(templateId, out var stack) && stack.Count > 0)
            {
                return stack.Pop();
            }

            if (_templates.TryGetValue(templateId, out var factory))
            {
                var created = factory();
                if (created == null)
                {
                    throw new UIException(EUIErrorCode.LoadFailed,
                        $"UGUILIST: 模板工厂返回空实例 '{templateId}'。");
                }

                return created;
            }

            if (ItemFactory != null)
            {
                var fallback = ItemFactory(index);
                if (fallback != null)
                {
                    return fallback;
                }
            }

            return CreatePlaceholder(0);
        }

        /// <summary>
        /// 释放指定索引：停用并归还池或本地回收栈。
        /// </summary>
        /// <param name="index">条目索引。</param>
        private void Release(int index)
        {
            if (!_active.TryGetValue(index, out var item))
            {
                return;
            }

            _active.Remove(index);
            if (!_activeTemplates.TryGetValue(index, out var templateId))
            {
                templateId = UIListDefaults.DEFAULT_TEMPLATE_ID;
            }

            _activeTemplates.Remove(index);
            if (item == null)
            {
                return;
            }

            if (ObjectPool != null && _pooledTemplates.ContainsKey(templateId))
            {
                ObjectPool.Despawn(item.gameObject);
                return;
            }

            item.gameObject.SetActive(false);
            if (!_free.TryGetValue(templateId, out var stack))
            {
                stack = new Stack<RectTransform>(8);
                _free[templateId] = stack;
            }

            stack.Push(item);
        }

        /// <summary>
        /// 释放全部激活实例。
        /// </summary>
        private void ReleaseAll()
        {
            if (_active.Count == 0)
            {
                return;
            }

            var indices = new List<int>(_active.Keys);
            for (var i = 0; i < indices.Count; i++)
            {
                Release(indices[i]);
            }
        }

        /// <summary>
        /// 设置实例锚点、尺寸与网格位置（左上锚点假设）。
        /// </summary>
        /// <param name="index">条目索引。</param>
        /// <param name="item">实例。</param>
        private void Position(int index, RectTransform item)
        {
            var columns = Columns < 1 ? 1 : Columns;
            var row = index / columns;
            var column = index % columns;
            var rowTop = _rowOffsets[row];
            var rowHeight = _rowOffsets[row + 1] - rowTop;
            item.anchorMin = new Vector2(0f, 1f);
            item.anchorMax = new Vector2(0f, 1f);
            item.pivot = new Vector2(0f, 1f);
            item.sizeDelta = new Vector2(ItemSize.x, rowHeight);
            var offset = index == _dragIndex ? _dragOffset : Vector2.zero;
            item.anchoredPosition = new Vector2(column * (ItemSize.x + Spacing.x), -rowTop) + offset;
        }

        /// <summary>
        /// 按内容本地坐标取条目索引（拖拽命中）：越界、空白区或未启用虚拟化时为 -1。
        /// </summary>
        /// <param name="localPoint">相对内容节点（左上锚点）的本地坐标。</param>
        /// <returns>条目索引。</returns>
        public int IndexAtContentPoint(Vector2 localPoint)
        {
            if (!Virtualize || _count == 0)
            {
                return -1;
            }

            EnsureLayout();
            var columns = Columns < 1 ? 1 : Columns;
            var fromTop = -localPoint.y;
            if (fromTop < 0f || _layoutRows < 1)
            {
                return -1;
            }

            var total = _rowOffsets[_layoutRows];
            if (fromTop > total)
            {
                return -1;
            }

            var row = FindRowAtOrBefore(fromTop);
            var column = 0;
            if (columns > 1)
            {
                var stride = ItemSize.x + Spacing.x;
                column = stride > 0f ? Mathf.FloorToInt(Mathf.Max(0f, localPoint.x) / stride) : 0;
                column = Mathf.Clamp(column, 0, columns - 1);
            }

            var index = row * columns + column;
            return index >= 0 && index < _count ? index : -1;
        }

        /// <summary>
        /// 取条目所在行的顶部偏移（内容本地，向下为正）。
        /// </summary>
        /// <param name="index">条目索引。</param>
        /// <returns>行顶偏移；越界为 0。</returns>
        public float GetRowTop(int index)
        {
            if (!Virtualize || index < 0)
            {
                return 0f;
            }

            EnsureLayout();
            var columns = Columns < 1 ? 1 : Columns;
            var row = index / columns;
            return row >= 0 && row < _layoutRows ? _rowOffsets[row] : 0f;
        }

        /// <summary>
        /// 设置拖拽条目偏移：该索引的实例随指针移动，其余条目保持布局位置。
        /// </summary>
        /// <param name="index">条目索引。</param>
        /// <param name="offset">相对布局位置的偏移。</param>
        public void SetItemDragOffset(int index, Vector2 offset)
        {
            _dragIndex = index;
            _dragOffset = offset;
            if (_active.TryGetValue(index, out var item))
            {
                Position(index, item);
            }
        }

        /// <summary>
        /// 清除拖拽偏移并把被拖条目放回布局位置。
        /// </summary>
        public void ClearItemDragOffset()
        {
            var index = _dragIndex;
            _dragIndex = -1;
            _dragOffset = Vector2.zero;
            if (index >= 0 && _active.TryGetValue(index, out var item))
            {
                Position(index, item);
            }
        }

        /// <summary>
        /// 显示插入指示器到指定条目所在行顶。
        /// </summary>
        /// <param name="index">目标条目索引。</param>
        public void ShowDropIndicator(int index)
        {
            if (DropIndicator == null)
            {
                return;
            }

            DropIndicator.anchoredPosition = new Vector2(0f, -GetRowTop(index));
            if (!DropIndicator.gameObject.activeSelf)
            {
                DropIndicator.gameObject.SetActive(true);
            }
        }

        /// <summary>
        /// 隐藏插入指示器。
        /// </summary>
        public void HideDropIndicator()
        {
            if (DropIndicator != null && DropIndicator.gameObject.activeSelf)
            {
                DropIndicator.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 更新内容高度（虚拟化模式）。
        /// </summary>
        private void UpdateContentSize()
        {
            if (_rect == null)
            {
                _rect = transform as RectTransform;
            }

            if (_rect == null)
            {
                return;
            }

            EnsureLayout();
            var height = _layoutRows > 0 ? _rowOffsets[_layoutRows] : 0f;
            _rect.sizeDelta = new Vector2(_rect.sizeDelta.x, height);
        }

        /// <summary>
        /// 按当前数量、列数、尺寸、间距与行高提供器重建行前缀偏移表。
        /// </summary>
        private void EnsureLayout()
        {
            var columns = Columns < 1 ? 1 : Columns;
            if (!_layoutDirty && _layoutCount == _count && _layoutColumns == columns
                && _layoutItemSize == ItemSize && _layoutSpacing == Spacing
                && Equals(_layoutProvider, ItemHeightProvider))
            {
                return;
            }

            _layoutDirty = false;
            _layoutCount = _count;
            _layoutColumns = columns;
            _layoutItemSize = ItemSize;
            _layoutSpacing = Spacing;
            _layoutProvider = ItemHeightProvider;

            var rows = columns == 1 && ItemHeightProvider != null
                ? _count
                : (_count + columns - 1) / columns;
            var required = rows + 1;
            if (_rowOffsets.Length < required)
            {
                // 容量按几何增长：只在新容量不足时重新分配，避免每次结构变更重新分配整表。
                var capacity = _rowOffsets.Length == 0 ? 16 : _rowOffsets.Length * 2;
                System.Array.Resize(ref _rowOffsets, Mathf.Max(required, capacity));
            }

            var y = 0f;
            for (var row = 0; row < rows; row++)
            {
                _rowOffsets[row] = y;
                y += RowHeight(row);
                if (row < rows - 1)
                {
                    y += Spacing.y;
                }
            }

            _rowOffsets[rows] = y;
            _layoutRows = rows;
        }

        /// <summary>
        /// 取指定行的行高：单列且有提供器时按行问，否则用单元格高度。
        /// </summary>
        /// <param name="row">行索引。</param>
        /// <returns>行高。</returns>
        private float RowHeight(int row)
        {
            if (Columns <= 1 && ItemHeightProvider != null)
            {
                var height = ItemHeightProvider(row);
                return height > 0f ? height : 0.01f;
            }

            return ItemSize.y;
        }

        /// <summary>
        /// 二分定位：行顶不大于给定像素的最后一个行索引。
        /// </summary>
        /// <param name="value">像素偏移。</param>
        /// <returns>行索引（无行时为 0）。</returns>
        private int FindRowAtOrBefore(float value)
        {
            var rows = _layoutRows;
            if (rows <= 0)
            {
                return 0;
            }

            var low = 0;
            var high = rows - 1;
            while (low < high)
            {
                var mid = (low + high + 1) / 2;
                if (_rowOffsets[mid] <= value)
                {
                    low = mid;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return low;
        }

        /// <summary>
        /// 二分定位：行底不小于给定像素的第一个行索引。
        /// </summary>
        /// <param name="value">像素偏移。</param>
        /// <returns>行索引（无行时为 0）。</returns>
        private int FindRowAtOrAfter(float value)
        {
            var rows = _layoutRows;
            if (rows <= 0)
            {
                return 0;
            }

            var low = 0;
            var high = rows - 1;
            while (low < high)
            {
                var mid = (low + high) / 2;
                if (_rowOffsets[mid + 1] >= value)
                {
                    high = mid;
                }
                else
                {
                    low = mid + 1;
                }
            }

            return low;
        }

        /// <summary>
        /// 解析可见高度：显式覆盖优先，其次上游 ScrollRect 视口。
        /// </summary>
        /// <returns>可见高度；无法解析为 0（表示全部可见）。</returns>
        private float ResolveViewportHeight()
        {
            if (ViewportHeight > 0f)
            {
                return ViewportHeight;
            }

            if (_scrollRect == null)
            {
                _scrollRect = GetComponentInParent<ScrollRect>();
            }

            return _scrollRect != null && _scrollRect.viewport != null
                ? _scrollRect.viewport.rect.height
                : 0f;
        }

        /// <summary>
        /// 解析滚动偏移：内容节点自身锚点位置的负值。
        /// </summary>
        /// <returns>滚动偏移。</returns>
        private float ResolveScrollOffset()
        {
            if (_rect == null)
            {
                _rect = transform as RectTransform;
            }

            return _rect != null ? Mathf.Max(0f, -_rect.anchoredPosition.y) : 0f;
        }

        /// <summary>
        /// 更新“接近末尾”信号：进入末尾预取范围时返回真（每次进入只一次），离开范围时重新武装。
        /// </summary>
        /// <param name="viewport">可见高度；不大于 0 表示无视口，不触发。</param>
        /// <param name="lastRow">可见区间末行。</param>
        /// <param name="rows">总行数。</param>
        /// <returns>本次是否应触发加载更多。</returns>
        private bool UpdateLoadMoreSignal(float viewport, int lastRow, int rows)
        {
            var threshold = PrefetchRowThreshold < 0 ? 0 : PrefetchRowThreshold;
            var isNearEnd = viewport > 0f && rows > 0 && lastRow >= Mathf.Max(0, rows - 1 - threshold);
            if (!isNearEnd)
            {
                _loadMoreNotified = false;
                return false;
            }

            if (_loadMoreNotified)
            {
                return false;
            }

            _loadMoreNotified = true;
            return true;
        }

        /// <summary>
        /// 构造内置占位项。
        /// </summary>
        /// <param name="index">项索引。</param>
        /// <returns>占位项。</returns>
        private static RectTransform CreatePlaceholder(int index)
        {
            var placeholder = new GameObject("Item" + index, typeof(RectTransform));
            return (RectTransform)placeholder.transform;
        }
    }

}
