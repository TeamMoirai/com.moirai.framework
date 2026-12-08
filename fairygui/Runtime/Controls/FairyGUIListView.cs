using System;
using System.Collections.Generic;
using FairyGUI;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.Lists;

namespace Moirai.Plugin.FairyGUI.Controls
{
    /// <summary>
    /// FairyGUI 列表控件：封装 <see cref="GList"/> 的原生虚拟列表，并提供多模板、网格列数与状态视图。。
    /// </summary>
    /// <remarks>
    /// <see cref="Virtualize"/> 为真（默认）时由本类接管 <see cref="GList.itemProvider"/> 与 <see cref="GList.itemRenderer"/>：
    /// 模板按 <see cref="TemplateSelector"/> 解析为资源 URL，条目实例由 GList 按视口创建与复用。 <br />
    /// 为假时保持旧语义：只写 <see cref="GList.numItems"/>，渲染与模板归业务自持。 <br />
    /// 局限：GList 的列宽/行高取自模板资源，本桥不提供行高提供器，可变行高按原生能力声明（单列/单行由模板资源自然决定）。
    /// </remarks>
    public sealed class FairyGUIListView : IListView, IUIListViewVirtualization
    {
        /// <summary>目标列表组件。</summary>
        private readonly GList _list;

        /// <summary>模板标识 → 资源 URL。</summary>
        private readonly Dictionary<string, string> _templates =
            new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>已物化的条目索引 → 条目对象。</summary>
        private readonly Dictionary<int, GObject> _active = new Dictionary<int, GObject>(32);

        /// <summary>状态 → 状态视图。</summary>
        private readonly Dictionary<EUIListState, GObject> _stateViews =
            new Dictionary<EUIListState, GObject>();

        /// <summary>是否已接管 GList 的虚拟列表回调。</summary>
        private bool _installed;

        /// <summary>
        /// 构造列表控件。
        /// </summary>
        /// <param name="list">目标列表组件。</param>
        public FairyGUIListView(GList list)
        {
            _list = list ?? throw new ArgumentNullException(nameof(list));
        }

        /// <summary>获取目标列表组件。</summary>
        public GList Target => _list;

        /// <summary>获取或设置是否启用虚拟列表模式；默认真。</summary>
        public bool Virtualize { get; set; } = true;

        /// <summary>获取或设置网格列数；默认 1（单列）。</summary>
        public int Columns { get; set; } = 1;

        /// <summary>获取或设置模板选择器：按索引返回模板标识；空值用默认模板。</summary>
        public Func<int, string> TemplateSelector { get; set; }

        /// <summary>获取或设置条目绑定回调：索引与已物化的条目对象。</summary>
        public Action<int, GObject> ItemBinder { get; set; }

        /// <summary>获取当前列表状态（由 <see cref="SetState"/> 写入）。</summary>
        public EUIListState State { get; private set; }

        /// <summary>获取当前物化的条目数量。</summary>
        public int ActiveItemCount => _active.Count;

        /// <summary>获取当前项数量（GList 虚拟模式为总数）。</summary>
        public int ItemCount => _list != null ? _list.numItems : 0;

        /// <summary>
        /// 设置项数量：虚拟化模式下按列数应用布局并写入 numItems。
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
                _list.numItems = count;
                return;
            }

            Install();
            ApplyLayout();
            _list.numItems = count;
        }

        /// <summary>
        /// 取指定索引的项容器（虚拟化模式下仅返回当前物化的条目）。
        /// </summary>
        /// <param name="index">项索引。</param>
        /// <returns>条目对象；未物化或越界为 <c>null</c>。</returns>
        public object GetItemRoot(int index)
        {
            if (Virtualize)
            {
                return _active.TryGetValue(index, out var item) ? item : null;
            }

            if (_list == null || index < 0 || index >= _list.numItems)
            {
                return null;
            }

            return _list.GetChildAt(index);
        }

        /// <summary>
        /// 刷新可见项；GList 自行处理滚动，强制时重新绑定当前可见项。
        /// </summary>
        /// <param name="force">是否强制重绑。</param>
        public void RefreshVisible(bool force = false)
        {
            if (!Virtualize || !_installed)
            {
                return;
            }

            _list.RefreshVirtualList();
        }

        /// <summary>
        /// 按当前列数重建布局并刷新。
        /// </summary>
        public void Relayout()
        {
            if (!Virtualize)
            {
                return;
            }

            Install();
            ApplyLayout();
            _list.RefreshVirtualList();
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
                    pair.Value.visible = pair.Key == state;
                }
            }
        }

        /// <summary>
        /// 登记状态视图：切换到对应状态时显示，其余状态隐藏。
        /// </summary>
        /// <param name="state">状态。</param>
        /// <param name="view">状态视图。</param>
        public void SetStateView(EUIListState state, GObject view)
        {
            if (view == null)
            {
                _stateViews.Remove(state);
                return;
            }

            _stateViews[state] = view;
            view.visible = false;
        }

        /// <summary>
        /// 增量落地一次集合变更。
        /// </summary>
        /// <param name="changeType">变更类型。</param>
        /// <param name="index">变更索引（当前实现只用于替换/移动后的重绑提示）。</param>
        /// <param name="newCount">变更后项数量。</param>
        public void ApplyIncremental(ECollectionChangeType changeType, int index, int newCount)
        {
            SetItemCount(newCount);
            if (Virtualize
                && (changeType == ECollectionChangeType.Replace || changeType == ECollectionChangeType.Move))
            {
                RefreshVisible(true);
            }
        }

        /// <summary>
        /// 注册模板：模板标识映射到 FairyGUI 资源 URL。
        /// </summary>
        /// <param name="templateId">模板标识。</param>
        /// <param name="url">资源 URL（如 <c>ui://Package/Component</c>）。</param>
        public void RegisterTemplate(string templateId, string url)
        {
            if (string.IsNullOrWhiteSpace(templateId))
            {
                throw new UIException(EUIErrorCode.InvalidRequest, "FAIRYLIST: 模板标识为空。");
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"FAIRYLIST: 模板 '{templateId}' 的资源 URL 为空。");
            }

            _templates[templateId] = url;
        }

        /// <summary>
        /// 清空模板注册（不销毁已物化条目）。
        /// </summary>
        public void ClearTemplates()
        {
            _templates.Clear();
        }

        /// <summary>
        /// 接管 GList 的虚拟列表回调（幂等）。
        /// </summary>
        private void Install()
        {
            if (_installed)
            {
                return;
            }

            _list.itemProvider = ResolveUrl;
            _list.itemRenderer = BindItem;
            _list.SetVirtual();
            _installed = true;
        }

        /// <summary>
        /// 按列数应用列表布局：单列走 SingleColumn，多列走 FlowHorizontal + columnCount。
        /// </summary>
        private void ApplyLayout()
        {
            var columns = Columns < 1 ? 1 : Columns;
            if (columns <= 1)
            {
                if (_list.layout != ListLayoutType.SingleColumn)
                {
                    _list.layout = ListLayoutType.SingleColumn;
                }
            }
            else
            {
                if (_list.layout != ListLayoutType.FlowHorizontal)
                {
                    _list.layout = ListLayoutType.FlowHorizontal;
                }

                if (_list.columnCount != columns)
                {
                    _list.columnCount = columns;
                }
            }
        }

        /// <summary>
        /// 按索引解析模板 URL；未注册回退列表默认项，两者皆空则抛结构化失败。
        /// </summary>
        /// <param name="index">条目索引。</param>
        /// <returns>资源 URL。</returns>
        private string ResolveUrl(int index)
        {
            var templateId = TemplateSelector?.Invoke(index);
            if (string.IsNullOrEmpty(templateId))
            {
                templateId = UIListDefaults.DEFAULT_TEMPLATE_ID;
            }

            if (_templates.TryGetValue(templateId, out var url) && !string.IsNullOrEmpty(url))
            {
                return url;
            }

            if (!string.IsNullOrEmpty(_list.defaultItem))
            {
                return _list.defaultItem;
            }

            throw new UIException(EUIErrorCode.InvalidRequest,
                $"FAIRYLIST: 模板未注册 '{templateId}'，列表也没有 defaultItem。");
        }

        /// <summary>
        /// 条目物化回调：登记索引并转交业务绑定。
        /// </summary>
        /// <param name="index">条目索引。</param>
        /// <param name="item">条目对象。</param>
        private void BindItem(int index, GObject item)
        {
            if (item == null)
            {
                return;
            }

            List<int> stale = null;
            foreach (var pair in _active)
            {
                if (pair.Key != index && ReferenceEquals(pair.Value, item))
                {
                    stale ??= new List<int>(2);
                    stale.Add(pair.Key);
                }
            }

            if (stale != null)
            {
                for (var i = 0; i < stale.Count; i++)
                {
                    _active.Remove(stale[i]);
                }
            }

            _active[index] = item;
            ItemBinder?.Invoke(index, item);
        }
    }
}
