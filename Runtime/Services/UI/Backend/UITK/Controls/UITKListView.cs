using System;
using System.Collections.Generic;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.Lists;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.UITK.Controls
{
    /// <summary>
    /// UITK 列表控件：封装 <see cref="ListView"/> 的原生虚拟化，并提供多模板、网格行分组与状态视图。
    /// </summary>
    /// <remarks>
    /// <see cref="Virtualize"/> 为假时保持旧“数量水位”语义（由业务自持 itemsSource 与 makeItem）。 <br />
    /// 为真时由本类拥有 <see cref="ListView.makeItem"/> / <see cref="ListView.bindItem"/>：一个 <see cref="ListView"/> 项对应一行，
    /// 单列时一行一个单元格；多列时一行按 <see cref="Columns"/> 均分单元格，模板按 <see cref="TemplateSelector"/> 选择。 <br />
    /// 行高固定为 <see cref="ItemHeight"/>（UITK 动态行高与本类的行分组不兼容，不声明支持）。
    /// </remarks>
    public sealed class UITKListView : IListView, IUIListViewVirtualization
    {
        /// <summary>目标列表元素。</summary>
        private readonly ListView _listView;

        /// <summary>行占位源（ListView.itemsSource 要求非空 IList；每项对应一行）。</summary>
        private readonly List<int> _rows = new List<int>(16);

        /// <summary>模板工厂表。</summary>
        private readonly Dictionary<string, Func<VisualElement>> _templates =
            new Dictionary<string, Func<VisualElement>>(StringComparer.Ordinal);

        /// <summary>已物化的条目索引 → 单元格根。</summary>
        private readonly Dictionary<int, VisualElement> _active = new Dictionary<int, VisualElement>(32);

        /// <summary>单元格当前承载的模板标识。</summary>
        private readonly Dictionary<VisualElement, string> _cellTemplates =
            new Dictionary<VisualElement, string>();

        /// <summary>行容器上一次绑定的条目索引；行复用时据此清账。</summary>
        private readonly Dictionary<VisualElement, int[]> _rowBindings = new Dictionary<VisualElement, int[]>();

        /// <summary>状态 → 状态视图。</summary>
        private readonly Dictionary<EUIListState, VisualElement> _stateViews =
            new Dictionary<EUIListState, VisualElement>();

        /// <summary>虚拟化条目总数。</summary>
        private int _count;

        /// <summary>旧模式数量水位。</summary>
        private int _watermark;

        /// <summary>是否已接管 ListView 的项工厂。</summary>
        private bool _installed;

        /// <summary>
        /// 构造 UITK 列表控件。
        /// </summary>
        /// <param name="listView">目标列表元素。</param>
        public UITKListView(ListView listView)
        {
            _listView = listView ?? throw new ArgumentNullException(nameof(listView));
        }

        /// <summary>获取目标列表元素。</summary>
        public ListView Target => _listView;

        /// <summary>获取或设置是否启用虚拟化模式；默认假（保持旧水位语义）。</summary>
        public bool Virtualize { get; set; }

        /// <summary>获取或设置网格列数；默认 1（单列）。</summary>
        public int Columns { get; set; } = 1;

        /// <summary>获取或设置行高（虚拟化模式）；默认 40。</summary>
        public float ItemHeight { get; set; } = 40f;

        /// <summary>获取或设置模板选择器：按索引返回模板标识；空值用默认模板。</summary>
        public Func<int, string> TemplateSelector { get; set; }

        /// <summary>获取或设置条目绑定回调：索引与单元格根（已选模板、已物化）。</summary>
        public Action<int, VisualElement> ItemBinder { get; set; }

        /// <summary>获取当前列表状态（由 <see cref="SetState"/> 写入）。</summary>
        public EUIListState State { get; private set; }

        /// <summary>获取虚拟化模式下当前物化的条目数量。</summary>
        public int ActiveItemCount => _active.Count;

        /// <summary>获取当前项数量（虚拟化取总数，旧模式取水位）。</summary>
        public int ItemCount => Virtualize ? _count : _watermark;

        /// <summary>
        /// 设置项数量：虚拟化模式按列数换算行数并刷新；旧模式只记水位。
        /// </summary>
        /// <param name="count">目标项数量。</param>
        public void SetItemCount(int count)
        {
            if (count < 0)
            {
                count = 0;
            }

            if (!Virtualize)
            {
                _watermark = count;
                if (_listView.itemsSource == null)
                {
                    _listView.Rebuild();
                }

                return;
            }

            _count = count;
            EnsureInstalled();
            TrimActive();
            RebuildRows();
            if (count == 0)
            {
                _active.Clear();
                _rowBindings.Clear();
            }

            _listView.itemsSource = null;
            _listView.itemsSource = _rows;
            _listView.RefreshItems();
        }

        /// <summary>
        /// 取指定索引的项容器（虚拟化模式下仅返回当前物化的单元格根）。
        /// </summary>
        /// <param name="index">项索引。</param>
        /// <returns>单元格根；未物化或越界为 <c>null</c>。</returns>
        public object GetItemRoot(int index)
        {
            if (!Virtualize)
            {
                return null;
            }

            return _active.TryGetValue(index, out var cell) ? cell : null;
        }

        /// <summary>
        /// 强制重绑当前可见项；UITK 自行处理滚动，非强制调用为空操作。
        /// </summary>
        /// <param name="force">是否强制重绑。</param>
        public void RefreshVisible(bool force = false)
        {
            if (!Virtualize || !_installed)
            {
                return;
            }

            if (force)
            {
                _listView.RefreshItems();
            }
        }

        /// <summary>
        /// 按当前行高与列数重建布局并重绑。
        /// </summary>
        public void Relayout()
        {
            if (!Virtualize)
            {
                return;
            }

            EnsureInstalled();
            _listView.fixedItemHeight = ItemHeight;
            _active.Clear();
            _rowBindings.Clear();
            _cellTemplates.Clear();
            RebuildRows();
            _listView.Rebuild();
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
                    pair.Value.style.display = pair.Key == state ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }
        }

        /// <summary>
        /// 登记状态视图：切换到对应状态时显示，其余状态隐藏。
        /// </summary>
        /// <param name="state">状态。</param>
        /// <param name="view">状态视图根元素。</param>
        public void SetStateView(EUIListState state, VisualElement view)
        {
            if (view == null)
            {
                _stateViews.Remove(state);
                return;
            }

            _stateViews[state] = view;
            view.style.display = DisplayStyle.None;
        }

        /// <summary>
        /// 增量落地一次集合变更。
        /// </summary>
        /// <param name="changeType">变更类型。</param>
        /// <param name="index">变更索引（当前实现只用于替换/移动后的重绑提示）。</param>
        /// <param name="newCount">变更后项数量。</param>
        public void ApplyIncremental(ECollectionChangeType changeType, int index, int newCount)
        {
            if (!Virtualize)
            {
                SetItemCount(newCount);
                return;
            }

            SetItemCount(newCount);
            if (changeType == ECollectionChangeType.Replace || changeType == ECollectionChangeType.Move)
            {
                _listView.RefreshItems();
            }
        }

        /// <summary>
        /// 注册模板工厂。
        /// </summary>
        /// <param name="templateId">模板标识。</param>
        /// <param name="factory">实例工厂。</param>
        public void RegisterTemplate(string templateId, Func<VisualElement> factory)
        {
            if (string.IsNullOrEmpty(templateId))
            {
                throw new UIException(EUIErrorCode.InvalidRequest, "UITKLIST: 模板标识为空。");
            }

            _templates[templateId] = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        /// <summary>
        /// 注册 UXML 模板（按资产实例化）。
        /// </summary>
        /// <param name="templateId">模板标识。</param>
        /// <param name="asset">UXML 资产。</param>
        public void RegisterTemplate(string templateId, VisualTreeAsset asset)
        {
            if (asset == null)
            {
                throw new ArgumentNullException(nameof(asset));
            }

            RegisterTemplate(templateId, asset.Instantiate);
        }

        /// <summary>
        /// 清空模板注册（不销毁已物化实例）。
        /// </summary>
        public void ClearTemplates()
        {
            _templates.Clear();
        }

        /// <summary>
        /// 接管 ListView 的项工厂（幂等）。
        /// </summary>
        private void EnsureInstalled()
        {
            if (_installed)
            {
                return;
            }

            _listView.fixedItemHeight = ItemHeight;
            _listView.selectionType = SelectionType.None;
            _listView.makeItem = CreateRow;
            _listView.bindItem = BindRow;
            _listView.unbindItem = UnbindRow;
            _installed = true;
        }

        /// <summary>
        /// 按条目数与列数重建行占位源。
        /// </summary>
        private void RebuildRows()
        {
            var columns = Columns < 1 ? 1 : Columns;
            var rows = (_count + columns - 1) / columns;
            if (_rows.Count == rows)
            {
                return;
            }

            _rows.Clear();
            for (var i = 0; i < rows; i++)
            {
                _rows.Add(i);
            }
        }

        /// <summary>
        /// 丢弃超出当前条目数的物化登记。
        /// </summary>
        private void TrimActive()
        {
            if (_active.Count == 0)
            {
                return;
            }

            List<int> stale = null;
            foreach (var pair in _active)
            {
                if (pair.Key >= _count)
                {
                    stale ??= new List<int>(4);
                    stale.Add(pair.Key);
                }
            }

            if (stale == null)
            {
                return;
            }

            for (var i = 0; i < stale.Count; i++)
            {
                _active.Remove(stale[i]);
            }
        }

        /// <summary>
        /// 创建行容器。
        /// </summary>
        /// <returns>行容器。</returns>
        private static VisualElement CreateRow()
        {
            var row = new VisualElement { name = "Row" };
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexGrow = 0f;
            return row;
        }

        /// <summary>
        /// 绑定一行：按列数逐个单元格取模板并回调。
        /// </summary>
        /// <param name="row">行容器。</param>
        /// <param name="rowIndex">行索引。</param>
        private void BindRow(VisualElement row, int rowIndex)
        {
            var columns = Columns < 1 ? 1 : Columns;
            if (row == null)
            {
                return;
            }

            if (_rowBindings.TryGetValue(row, out var previous))
            {
                for (var i = 0; i < previous.Length; i++)
                {
                    if (previous[i] >= 0)
                    {
                        _active.Remove(previous[i]);
                    }
                }
            }

            EnsureCells(row, columns);
            var bound = new int[columns];
            for (var column = 0; column < columns; column++)
            {
                var index = rowIndex * columns + column;
                var cell = row[column];
                if (index >= _count)
                {
                    cell.style.display = DisplayStyle.None;
                    bound[column] = -1;
                    continue;
                }

                cell.style.display = DisplayStyle.Flex;
                var templateId = ResolveTemplateId(index);
                if (!_cellTemplates.TryGetValue(cell, out var current)
                    || !string.Equals(current, templateId, StringComparison.Ordinal))
                {
                    cell.Clear();
                    cell.Add(CreateTemplate(templateId));
                    _cellTemplates[cell] = templateId;
                }

                _active[index] = cell;
                bound[column] = index;
                ItemBinder?.Invoke(index, cell);
            }

            _rowBindings[row] = bound;
        }

        /// <summary>
        /// 行容器被回收时清掉它上一次的条目登记。
        /// </summary>
        /// <param name="row">行容器。</param>
        /// <param name="rowIndex">行索引。</param>
        private void UnbindRow(VisualElement row, int rowIndex)
        {
            if (row == null || !_rowBindings.TryGetValue(row, out var previous))
            {
                return;
            }

            for (var i = 0; i < previous.Length; i++)
            {
                if (previous[i] >= 0)
                {
                    _active.Remove(previous[i]);
                }
            }

            _rowBindings.Remove(row);
        }

        /// <summary>
        /// 按列数对齐行内单元格数量。
        /// </summary>
        /// <param name="row">行容器。</param>
        /// <param name="columns">列数。</param>
        private void EnsureCells(VisualElement row, int columns)
        {
            while (row.childCount < columns)
            {
                var cell = new VisualElement { name = "Cell" };
                cell.style.flexGrow = 1f;
                cell.style.flexShrink = 1f;
                row.Add(cell);
            }

            while (row.childCount > columns)
            {
                var last = row[row.childCount - 1];
                _cellTemplates.Remove(last);
                row.RemoveAt(row.childCount - 1);
            }
        }

        /// <summary>
        /// 按模板标识创建实例。
        /// </summary>
        /// <param name="templateId">模板标识。</param>
        /// <returns>实例。</returns>
        private VisualElement CreateTemplate(string templateId)
        {
            if (!_templates.TryGetValue(templateId, out var factory))
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UITKLIST: 模板未注册 '{templateId}'；请先 RegisterTemplate。");
            }

            var instance = factory();
            if (instance == null)
            {
                throw new UIException(EUIErrorCode.LoadFailed,
                    $"UITKLIST: 模板工厂返回空实例 '{templateId}'。");
            }

            return instance;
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
    }
}
