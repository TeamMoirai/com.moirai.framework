using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Widgets
{
    /// <summary>
    /// 页签定义：标识、内容模板、内容工厂与保留策略。
    /// </summary>
    public sealed class UITabDefinition
    {
        /// <summary>
        /// 构造页签定义。
        /// </summary>
        /// <param name="tabId">页签标识（同一 TabWidget 内唯一）。</param>
        /// <param name="load">内容模板装载请求（挂载槽位可留空，由 TabWidget 解析）。</param>
        /// <param name="factory">内容 Widget 工厂；空值按 <see cref="UIWidget"/> 无参构造无法创建，必须显式提供。</param>
        /// <param name="keepAlive">切换离开后是否常驻（不参与缓存上限淘汰）。</param>
        public UITabDefinition(string tabId, UIWidgetLoadRequest load, Func<UIWidget> factory, bool keepAlive = true)
        {
            TabId = tabId;
            Load = load;
            Factory = factory;
            KeepAlive = keepAlive;
        }

        /// <summary>获取页签标识。</summary>
        public string TabId { get; }

        /// <summary>获取内容模板装载请求。</summary>
        public UIWidgetLoadRequest Load { get; }

        /// <summary>获取内容 Widget 工厂。</summary>
        public Func<UIWidget> Factory { get; }

        /// <summary>获取切换离开后是否常驻。</summary>
        public bool KeepAlive { get; }
    }

    /// <summary>
    /// 页签容器子视图：懒加载内容页、切换激活、常驻与缓存上限淘汰。
    /// </summary>
    /// <remarks>
    /// 内容页本身是 <see cref="UIWidget"/>，由本 Widget 的子视图树创建，父销毁即级联释放。 <br />
    /// 并发选择以选择代次收敛：更晚的选择接管激活态，较早的加载续体只完成装载、不篡改当前激活页。 <br />
    /// 缓存口径：<see cref="MaxCachedTabs"/> 只约束“已停用且 KeepAlive 为假”的内容页数量，超出按最久未用淘汰并销毁。
    /// </remarks>
    public sealed class UITabWidget : UIWidget
    {
        /// <summary>
        /// 页签槽位：定义、已建内容、在途装载与最近使用序。
        /// </summary>
        private sealed class TabSlot
        {
            /// <summary>页签定义。</summary>
            public UITabDefinition Definition;

            /// <summary>已建内容页；未加载为 <c>null</c>。</summary>
            public UIWidget Content;

            /// <summary>在途装载完成源；非空表示正在装载。</summary>
            public UniTaskCompletionSource<UIWidget> Pending;

            /// <summary>最近使用序（单调递增）。</summary>
            public long LastUsed;
        }

        /// <summary>页签槽位（按定义登记顺序）。</summary>
        private readonly List<TabSlot> _tabs = new List<TabSlot>(4);

        /// <summary>标识 → 槽位索引。</summary>
        private readonly Dictionary<string, TabSlot> _byId = new Dictionary<string, TabSlot>(StringComparer.Ordinal);

        /// <summary>选择代次：每次 Select 递增，旧续体据此放弃激活。</summary>
        private int _selectionVersion;

        /// <summary>最近使用序计数器。</summary>
        private long _useCounter;

        /// <summary>获取或设置非常驻停用页的缓存上限；默认 3。</summary>
        public int MaxCachedTabs { get; set; } = 3;

        /// <summary>获取当前激活页标识；未选择为 <c>null</c>。</summary>
        public string ActiveTabId { get; private set; }

        /// <summary>获取已加载内容页数量（含停用缓存页）。</summary>
        public int LoadedTabCount
        {
            get
            {
                var count = 0;
                for (var i = 0; i < _tabs.Count; i++)
                {
                    if (_tabs[i].Content != null)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>获取或设置内容页挂载槽位；默认取本 Widget 视图根，首次选择前可改写为 Binder 声明的容器。</summary>
        public object ContentMountRoot { get; set; }

        /// <summary>
        /// 登记一个页签。
        /// </summary>
        /// <param name="definition">页签定义。</param>
        public void AddTab(UITabDefinition definition)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            if (string.IsNullOrEmpty(definition.TabId))
            {
                throw new UIException(EUIErrorCode.InvalidRequest, "UITAB: 页签标识为空。");
            }

            if (definition.Factory == null)
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UITAB: 页签 '{definition.TabId}' 未提供内容工厂。");
            }

            if (IsDisposed)
            {
                throw new ObjectDisposedException(nameof(UITabWidget));
            }

            if (_byId.ContainsKey(definition.TabId))
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UITAB: 页签标识重复 '{definition.TabId}'。");
            }

            var slot = new TabSlot { Definition = definition };
            _byId.Add(definition.TabId, slot);
            _tabs.Add(slot);
        }

        /// <summary>
        /// 选择页签：未加载则懒加载，成功后激活该页并停用上一页。
        /// </summary>
        /// <param name="tabId">页签标识。</param>
        /// <param name="ct">调用方取消令牌。</param>
        /// <returns>激活的内容页。</returns>
        public async UniTask<UIWidget> SelectAsync(string tabId, CancellationToken ct = default)
        {
            if (IsDisposed)
            {
                throw new ObjectDisposedException(nameof(UITabWidget));
            }

            if (string.IsNullOrEmpty(tabId) || !_byId.TryGetValue(tabId, out var slot))
            {
                throw new UIException(EUIErrorCode.InvalidRequest, $"UITAB: 未登记的页签 '{tabId}'。");
            }

            ct.ThrowIfCancellationRequested();
            var version = ++_selectionVersion;
            var content = await EnsureLoadedAsync(slot);

            // 父级已销毁：内容页已由所属树回收，调用方按取消处理。
            if (IsDisposed)
            {
                throw new OperationCanceledException("UITAB: 页签容器已销毁。");
            }

            // 更晚的选择已接管：只完成装载，不改写激活态。
            if (version != _selectionVersion)
            {
                return content;
            }

            ActivateSlot(slot);
            return content;
        }

        /// <summary>
        /// 取指定页签已加载的内容页；未加载返回假。
        /// </summary>
        /// <param name="tabId">页签标识。</param>
        /// <param name="content">内容页。</param>
        /// <returns>已加载为真。</returns>
        public bool TryGetContent(string tabId, out UIWidget content)
        {
            content = null;
            return !string.IsNullOrEmpty(tabId) && _byId.TryGetValue(tabId, out var slot)
                && (content = slot.Content) != null;
        }

        /// <summary>
        /// 销毁本容器：清空槽位并交由基类级联释放内容页。
        /// </summary>
        protected override void OnDisposed()
        {
            ActiveTabId = null;
            _tabs.Clear();
            _byId.Clear();
        }

        /// <summary>
        /// 确保页签内容已加载；并发调用共享同一在途装载，装载只随容器寿命令牌取消。
        /// </summary>
        /// <param name="slot">页签槽位。</param>
        /// <returns>内容页。</returns>
        private async UniTask<UIWidget> EnsureLoadedAsync(TabSlot slot)
        {
            if (slot.Content != null)
            {
                return slot.Content;
            }

            var pending = slot.Pending;
            if (pending == null)
            {
                pending = new UniTaskCompletionSource<UIWidget>();
                slot.Pending = pending;
                // 装载只随容器寿命令牌取消：任一等待者取消不得中断其余等待者共享的装载。
                LoadSlotAsync(slot, pending, Context?.LifetimeToken ?? default).Forget();
            }

            // 宿主同步完成时 slot.Pending 已被清空，必须先看结果再挂等待。
            if (slot.Content != null)
            {
                return slot.Content;
            }

            // 装载不绑定任一等待者的取消令牌，等待者共享同一完成源。
            return await pending.Task;
        }

        /// <summary>
        /// 装载页签内容；结果与异常都收敛到在途完成源，失败可重试。
        /// </summary>
        /// <param name="slot">页签槽位。</param>
        /// <param name="pending">在途完成源。</param>
        /// <param name="ct">调用方取消令牌。</param>
        private async UniTaskVoid LoadSlotAsync(TabSlot slot, UniTaskCompletionSource<UIWidget> pending,
            CancellationToken ct)
        {
            try
            {
                var content = await Children.CreateAsync(slot.Definition.Factory,
                    BuildContentRequest(slot.Definition), ct);
                if (ReferenceEquals(slot.Pending, pending))
                {
                    slot.Pending = null;
                }

                slot.Content = content;
                pending.TrySetResult(content);
            }
            catch (OperationCanceledException)
            {
                if (ReferenceEquals(slot.Pending, pending))
                {
                    slot.Pending = null;
                }

                pending.TrySetCanceled();
            }
            catch (Exception exception)
            {
                if (ReferenceEquals(slot.Pending, pending))
                {
                    slot.Pending = null;
                }

                pending.TrySetException(exception);
            }
        }

        /// <summary>
        /// 构造内容页装载请求：挂载槽位取容器声明，缺省回落到本 Widget 视图根。
        /// </summary>
        /// <param name="definition">页签定义。</param>
        /// <returns>装载请求。</returns>
        private UIWidgetLoadRequest BuildContentRequest(UITabDefinition definition)
        {
            var mountRoot = ContentMountRoot ?? View?.Root;
            if (definition.Load.MountRoot != null)
            {
                mountRoot = definition.Load.MountRoot;
            }

            return new UIWidgetLoadRequest(definition.Load.TemplateId, definition.Load.AssetLocation, mountRoot,
                definition.Load.FromResources);
        }

        /// <summary>
        /// 激活目标页：停用上一页、更新使用序并淘汰超限缓存。
        /// </summary>
        /// <param name="slot">目标页签。</param>
        private void ActivateSlot(TabSlot slot)
        {
            if (!string.IsNullOrEmpty(ActiveTabId) && _byId.TryGetValue(ActiveTabId, out var previous)
                && !ReferenceEquals(previous, slot))
            {
                previous.Content?.Deactivate();
            }

            ActiveTabId = slot.Definition.TabId;
            slot.LastUsed = ++_useCounter;
            slot.Content?.Activate();
            TrimCache(slot);
        }

        /// <summary>
        /// 淘汰超限缓存：只统计已停用、非当前页且 KeepAlive 为假的页，最久未用优先销毁。
        /// </summary>
        /// <param name="active">当前激活页。</param>
        private void TrimCache(TabSlot active)
        {
            var limit = MaxCachedTabs < 0 ? 0 : MaxCachedTabs;
            var cached = 0;
            for (var i = 0; i < _tabs.Count; i++)
            {
                var candidate = _tabs[i];
                if (!ReferenceEquals(candidate, active) && candidate.Content != null
                    && !candidate.Definition.KeepAlive)
                {
                    cached++;
                }
            }

            while (cached > limit)
            {
                TabSlot oldest = null;
                for (var i = 0; i < _tabs.Count; i++)
                {
                    var candidate = _tabs[i];
                    if (ReferenceEquals(candidate, active) || candidate.Content == null
                        || candidate.Definition.KeepAlive)
                    {
                        continue;
                    }

                    if (oldest == null || candidate.LastUsed < oldest.LastUsed)
                    {
                        oldest = candidate;
                    }
                }

                if (oldest == null)
                {
                    return;
                }

                oldest.Content.Dispose();
                oldest.Content = null;
                cached--;
            }
        }
    }
}
