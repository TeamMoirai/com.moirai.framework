using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Lists
{
    /// <summary>
    /// 列表数据控制器：分页装载、刷新、版本化、稳定键去重与条目令牌。
    /// </summary>
    /// <typeparam name="TItem">条目类型。</typeparam>
    /// <remarks>
    /// 数据以 <see cref="ObservableList{TItem}"/> 暴露，增量变更直接复用集合绑定链路。 <br />
    /// 版本口径：<see cref="Version"/> 只在刷新/重置时推进，用于丢弃旧分页结果； <br />
    /// <see cref="Revision"/> 在任意集合变更时推进，用于 <see cref="GetToken"/> 签发的条目令牌失效（旧条目异步结果不覆盖新数据）。 <br />
    /// 控制器不引用任何后端类型；视图侧按 <see cref="GetTemplateId"/> 选模板、按令牌校验绑定。
    /// </remarks>
    public sealed class UIListDataController<TItem> : IDisposable
    {
        /// <summary>默认模板标识（数据未提供模板时）。</summary>
        public const string DEFAULT_TEMPLATE_ID = UIListDefaults.DEFAULT_TEMPLATE_ID;

        /// <summary>分页数据源。</summary>
        private readonly IUIPageSource<TItem> _pageSource;

        /// <summary>每页期望条数。</summary>
        private readonly int _pageSize;

        /// <summary>稳定键选择器；空值时要求条目实现 <see cref="IUIListItem"/>。</summary>
        private readonly Func<TItem, string> _itemIdSelector;

        /// <summary>模板选择器；空值时读 <see cref="IUIListItem.TemplateId"/> 或默认模板。</summary>
        private readonly Func<TItem, string> _templateSelector;

        /// <summary>当前数据集已出现过的稳定键（跨页去重）。</summary>
        private readonly HashSet<string> _keys = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>刷新取消源；新刷新会取消旧的。</summary>
        private CancellationTokenSource _refreshCancellation;

        /// <summary>生命期取消源；<see cref="Dispose"/> 时取消全部分页请求。</summary>
        private readonly CancellationTokenSource _lifetimeCancellation = new CancellationTokenSource();

        /// <summary>下一页游标。</summary>
        private string _nextCursor;

        /// <summary>是否还有更多页。</summary>
        private bool _hasMore;

        /// <summary>是否正在刷新。</summary>
        private bool _isRefreshing;

        /// <summary>是否正在加载更多。</summary>
        private bool _isLoadingMore;

        /// <summary>是否已销毁。</summary>
        private bool _isDisposed;

        /// <summary>
        /// 构造列表数据控制器。
        /// </summary>
        /// <param name="pageSource">分页数据源。</param>
        /// <param name="pageSize">每页期望条数；小于 1 按 1 处理。</param>
        /// <param name="itemIdSelector">稳定键选择器；空值要求条目实现 <see cref="IUIListItem"/>。</param>
        /// <param name="templateSelector">模板选择器；空值读数据契约或默认模板。</param>
        public UIListDataController(IUIPageSource<TItem> pageSource, int pageSize = 20,
            Func<TItem, string> itemIdSelector = null, Func<TItem, string> templateSelector = null)
        {
            _pageSource = pageSource ?? throw new ArgumentNullException(nameof(pageSource));
            _pageSize = pageSize < 1 ? 1 : pageSize;
            _itemIdSelector = itemIdSelector;
            _templateSelector = templateSelector;
            Items = new ObservableList<TItem>();
            Items.onCollectionChanged += OnItemsChanged;
            State = EUIListState.Empty;
        }

        /// <summary>获取条目集合（增量变更经集合绑定链路落地）。</summary>
        public ObservableList<TItem> Items { get; }

        /// <summary>获取当前数据状态。</summary>
        public EUIListState State { get; private set; }

        /// <summary>获取数据版本；刷新/重置推进。</summary>
        public int Version { get; private set; }

        /// <summary>获取条目代次；任意集合变更推进。</summary>
        public int Revision { get; private set; }

        /// <summary>获取是否还有更多页。</summary>
        public bool HasMore => _hasMore;

        /// <summary>获取每页期望条数。</summary>
        public int PageSize => _pageSize;

        /// <summary>获取是否正在刷新。</summary>
        public bool IsRefreshing => _isRefreshing;

        /// <summary>获取是否正在加载更多。</summary>
        public bool IsLoadingMore => _isLoadingMore;

        /// <summary>状态变更事件；只在状态实际变化时触发。</summary>
        public event Action<EUIListState> onStateChanged;

        /// <summary>
        /// 刷新：推进数据版本、取消旧刷新与在途旧结果、清空后重载首页。
        /// </summary>
        /// <param name="ct">调用方取消令牌。</param>
        /// <returns>成功为真；失败或取消为假，状态落在 <see cref="EUIListState.Error"/> 或空/已载入。</returns>
        public async UniTask<bool> RefreshAsync(CancellationToken ct = default)
        {
            ThrowIfDisposed();
            var version = ++Version;
            _isLoadingMore = false;
            var previous = _refreshCancellation;
            var current = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetimeCancellation.Token);
            _refreshCancellation = current;
            previous?.Cancel();
            previous?.Dispose();
            var token = current.Token;

            _isRefreshing = true;
            SetState(EUIListState.InitialLoading);
            ResetData();
            try
            {
                var page = await _pageSource.LoadPageAsync(null, _pageSize, token);
                if (version != Version || _isDisposed)
                {
                    return false;
                }

                AppendPage(page);
                SetState(Items.Count == 0
                    ? EUIListState.Empty
                    : _hasMore ? EUIListState.Loaded : EUIListState.NoMoreData);
                return true;
            }
            catch (OperationCanceledException)
            {
                if (version == Version && !_isDisposed)
                {
                    SetState(Items.Count == 0
                        ? EUIListState.Empty
                        : _hasMore ? EUIListState.Loaded : EUIListState.NoMoreData);
                }

                return false;
            }
            catch (Exception)
            {
                if (version == Version && !_isDisposed)
                {
                    SetState(EUIListState.Error);
                }

                return false;
            }
            finally
            {
                if (version == Version)
                {
                    _isRefreshing = false;
                }

                if (ReferenceEquals(_refreshCancellation, current))
                {
                    _refreshCancellation = null;
                }

                current.Dispose();
            }
        }

        /// <summary>
        /// 加载下一页：并发调用只放行一次；刷新后迟到的旧页结果按版本丢弃。
        /// </summary>
        /// <param name="ct">调用方取消令牌。</param>
        /// <returns>真正装载并应用了一页为真；无更多、正在刷新、并发重复或失败为假。</returns>
        public async UniTask<bool> LoadMoreAsync(CancellationToken ct = default)
        {
            ThrowIfDisposed();
            if (!_hasMore || _isRefreshing || _isLoadingMore || Items.Count == 0)
            {
                return false;
            }

            _isLoadingMore = true;
            var version = Version;
            SetState(EUIListState.LoadingMore);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetimeCancellation.Token);
            try
            {
                var page = await _pageSource.LoadPageAsync(_nextCursor, _pageSize, linked.Token);
                if (version != Version || _isDisposed)
                {
                    return false;
                }

                AppendPage(page);
                SetState(_hasMore ? EUIListState.Loaded : EUIListState.NoMoreData);
                return true;
            }
            catch (OperationCanceledException)
            {
                if (version == Version && !_isDisposed)
                {
                    SetState(_hasMore ? EUIListState.Loaded : EUIListState.NoMoreData);
                }

                return false;
            }
            catch (Exception)
            {
                if (version == Version && !_isDisposed)
                {
                    SetState(EUIListState.LoadMoreError);
                }

                return false;
            }
            finally
            {
                if (version == Version)
                {
                    _isLoadingMore = false;
                }
            }
        }

        /// <summary>
        /// 按当前状态重试：首载失败重刷首页，加载更多失败重试下一页。
        /// </summary>
        /// <param name="ct">调用方取消令牌。</param>
        /// <returns>重试成功为真。</returns>
        public UniTask<bool> RetryAsync(CancellationToken ct = default)
        {
            return State == EUIListState.LoadMoreError ? LoadMoreAsync(ct) : RefreshAsync(ct);
        }

        /// <summary>
        /// 取指定索引的条目令牌；绑定异步结果时携带，回来时用 <see cref="IsTokenCurrent"/> 校验。
        /// </summary>
        /// <param name="index">条目索引。</param>
        /// <returns>条目令牌；越界为默认值。</returns>
        public UIListItemToken GetToken(int index)
        {
            if (index < 0 || index >= Items.Count)
            {
                return default;
            }

            return new UIListItemToken(Revision, index, KeyOf(Items[index]));
        }

        /// <summary>
        /// 判断条目令牌是否仍对应当前数据：代次一致、索引有效且稳定键未变。
        /// </summary>
        /// <param name="token">绑定瞬间签发的令牌。</param>
        /// <returns>仍有效为真；迟到结果必须据此丢弃。</returns>
        public bool IsTokenCurrent(UIListItemToken token)
        {
            if (token.Revision != Revision || token.Index < 0 || token.Index >= Items.Count)
            {
                return false;
            }

            return string.Equals(KeyOf(Items[token.Index]), token.ItemId, StringComparison.Ordinal);
        }

        /// <summary>
        /// 取指定索引的稳定键。
        /// </summary>
        /// <param name="index">条目索引。</param>
        /// <returns>稳定键；越界为空。</returns>
        public string GetItemId(int index)
        {
            return index < 0 || index >= Items.Count ? null : KeyOf(Items[index]);
        }

        /// <summary>
        /// 取指定索引的模板标识。
        /// </summary>
        /// <param name="index">条目索引。</param>
        /// <returns>模板标识；越界或未提供时为默认模板。</returns>
        public string GetTemplateId(int index)
        {
            if (index < 0 || index >= Items.Count)
            {
                return DEFAULT_TEMPLATE_ID;
            }

            var templateId = _templateSelector != null
                ? _templateSelector(Items[index])
                : (Items[index] as IUIListItem)?.TemplateId;
            return string.IsNullOrEmpty(templateId) ? DEFAULT_TEMPLATE_ID : templateId;
        }

        /// <summary>
        /// 销毁控制器：取消在途请求并清空集合订阅；幂等。
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            Items.onCollectionChanged -= OnItemsChanged;
            _refreshCancellation?.Cancel();
            _refreshCancellation?.Dispose();
            _refreshCancellation = null;
            _lifetimeCancellation.Cancel();
            _lifetimeCancellation.Dispose();
            _keys.Clear();
            Items.Clear();
            onStateChanged = null;
        }

        /// <summary>
        /// 集合变更：推进条目代次（令牌按此失效）。
        /// </summary>
        /// <param name="change">集合变更。</param>
        private void OnItemsChanged(CollectionChange<TItem> change)
        {
            Revision++;
        }

        /// <summary>
        /// 清空数据、游标与去重表。
        /// </summary>
        private void ResetData()
        {
            _keys.Clear();
            _nextCursor = null;
            _hasMore = true;
            Items.Clear();
        }

        /// <summary>
        /// 应用一页数据：稳定键去重后逐条追加。
        /// </summary>
        /// <param name="page">页结果。</param>
        private void AppendPage(UIPageResult<TItem> page)
        {
            var items = page.Items;
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var key = KeyOf(item);
                if (!_keys.Add(key))
                {
                    continue;
                }

                Items.Add(item);
            }

            _nextCursor = page.NextCursor;
            _hasMore = page.HasMore && !string.IsNullOrEmpty(page.NextCursor);
        }

        /// <summary>
        /// 取条目稳定键；缺选择器且数据未实现契约即报错。
        /// </summary>
        /// <param name="item">条目。</param>
        /// <returns>稳定键。</returns>
        private string KeyOf(TItem item)
        {
            var key = _itemIdSelector != null ? _itemIdSelector(item) : (item as IUIListItem)?.ItemId;
            if (string.IsNullOrEmpty(key))
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    "UILIST: 条目缺少稳定键；请实现 IUIListItem.ItemId 或提供 itemIdSelector。");
            }

            return key;
        }

        /// <summary>
        /// 状态迁移：只在变化时赋值并发事件。
        /// </summary>
        /// <param name="state">目标状态。</param>
        private void SetState(EUIListState state)
        {
            if (State == state)
            {
                return;
            }

            State = state;
            onStateChanged?.Invoke(state);
        }

        /// <summary>
        /// 销毁后拒绝操作。
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(UIListDataController<TItem>));
            }
        }
    }
}
