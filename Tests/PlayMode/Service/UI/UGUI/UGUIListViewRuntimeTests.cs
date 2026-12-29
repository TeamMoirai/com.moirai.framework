using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Lists;
using Moirai.Atropos.UI.UGUI.Binding;
using Moirai.Atropos.UI.UGUI.Controls;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.Tests.PlayMode.UGUI
{
    /// <summary>
    /// UGUI 列表运行期行为：万条快速滚动的实例有界性，以及与分页控制器/集合落地器的联动。
    /// </summary>
    /// <remarks>含 await 的用例统一经 <see cref="UniTask.ToCoroutine"/> 包装（迭代器内禁止 await）。</remarks>
    public sealed class UGUIListViewRuntimeTests
    {
        private GameObject _root;
        private RectTransform _content;
        private UGUIListView _list;

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }

            _content = null;
            _list = null;
        }

        /// <summary>
        /// 万条数据_快速滚动_实例有界且每帧索引只绑定一次
        /// </summary>
        [UnityTest]
        public IEnumerator TenThousandItems_FastScroll_InstancesBoundedAndBindOncePerFrame() => UniTask.ToCoroutine(async () =>
        {
            var created = 0;
            var bound = 0;
            var list = CreateList(new Vector2(200f, 200f));
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, () =>
            {
                created++;
                return NewItem("Item");
            });
            list.ItemBinder = (index, item) => bound++;

            list.SetItemCount(10000);
            await UniTask.Yield();

            Assert.LessOrEqual(list.ActiveItemCount, 8, "只物化可见区间与缓冲行。");
            Assert.AreEqual(500000f, _content.sizeDelta.y, 0.01f);
            Assert.Greater(bound, 0, "可见条目必须经绑定回调。");

            for (var step = 0; step < 60; step++)
            {
                _content.anchoredPosition = new Vector2(0f, -(step * 7000f));
                list.RefreshVisible();

                var sampleIndex = step * 140 + 2;
                var root = list.GetItemRoot(sampleIndex) as RectTransform;
                Assert.IsNotNull(root, "第 " + step + " 步的可见条目必须物化。");
                Assert.AreEqual(-sampleIndex * 50f, root.anchoredPosition.y, 0.01f, "实例必须按索引定位。");
                Assert.LessOrEqual(list.ActiveItemCount, 8, "第 " + step + " 步实例数必须有界。");
                Assert.AreEqual(list.ActiveItemCount, CountActiveChildren(), "活跃实例必须全部登记，不留游离节点。");

                await UniTask.Yield();
            }

            Assert.LessOrEqual(created, 12, "回收复用后实例总量有界。");

            _content.anchoredPosition = new Vector2(0f, -499800f);
            list.RefreshVisible();

            Assert.LessOrEqual(list.ActiveItemCount, 8, "跳到末尾仍保持有界实例数。");
            Assert.IsNotNull(list.GetItemRoot(9999), "末尾条目必须可物化。");
        });

        /// <summary>
        /// 分页联动_滚到底加载下一页_跨页不重复且状态收口
        /// </summary>
        [UnityTest]
        public IEnumerator Paging_ScrollToBottomLoadsNextPage_NoDuplicatesAcrossPagesAndStateSettles() => UniTask.ToCoroutine(async () =>
        {
            var source = new PagedSource(pageSize: 20, pages: 3);
            var controller = new UIListDataController<PagedItem>(source, pageSize: 20);
            var dispatcher = new UGUICollectionBindDispatcher();
            var list = CreateList(new Vector2(200f, 200f));
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, () => NewItem("Row"));
            list.TemplateSelector = controller.GetTemplateId;
            list.ItemBinder = (index, item) =>
            {
                Assert.Less(index, controller.Items.Count, "绑定索引必须落在当前数据内。");
            };
            controller.onStateChanged += list.SetState;
            controller.Items.onCollectionChanged += change => dispatcher.Apply(list, controller.Items, change);

            Assert.IsTrue(await controller.RefreshAsync());
            dispatcher.Reset(list, controller.Items);
            await UniTask.Yield();

            Assert.AreEqual(20, list.ItemCount);
            Assert.LessOrEqual(list.ActiveItemCount, 8);

            var fires = 0;
            list.onLoadMoreRequested += () => fires++;

            // 20 行 × 50 = 1000 内容高，视口 200：滚到底部。
            _content.anchoredPosition = new Vector2(0f, -800f);
            list.RefreshVisible();
            Assert.AreEqual(1, fires, "滚到底触发一次加载更多。");

            list.RefreshVisible();
            Assert.AreEqual(1, fires, "同一位置不得重复触发。");

            Assert.IsTrue(await controller.LoadMoreAsync());
            await UniTask.Yield();

            Assert.AreEqual(40, controller.Items.Count);
            Assert.AreEqual(40, list.ItemCount, "追加页经集合落地器增量同步到列表。");
            Assert.AreEqual(1, fires, "追加后离开末尾，重新武装但不立即触发。");

            _content.anchoredPosition = new Vector2(0f, -1800f);
            list.RefreshVisible();
            Assert.AreEqual(2, fires);

            Assert.IsTrue(await controller.LoadMoreAsync());
            await UniTask.Yield();

            Assert.AreEqual(60, controller.Items.Count);
            Assert.AreEqual(EUIListState.NoMoreData, controller.State);
            Assert.IsFalse(controller.HasMore);
            Assert.IsFalse(await controller.LoadMoreAsync(), "无更多时不再发请求。");
            Assert.AreEqual(3, source.Calls);

            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < controller.Items.Count; i++)
            {
                Assert.IsTrue(ids.Add(controller.Items[i].ItemId), "跨页不得出现重复条目。");
            }

            controller.Dispose();
        });

        /// <summary>
        /// 在根下构建 ScrollRect + Viewport + Content 并挂列表。
        /// </summary>
        /// <param name="viewportSize">视口尺寸。</param>
        /// <returns>列表组件。</returns>
        private UGUIListView CreateList(Vector2 viewportSize)
        {
            _root = new GameObject("ListRoot", typeof(RectTransform));

            var scrollObject = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
            scrollObject.transform.SetParent(_root.transform, false);
            ((RectTransform)scrollObject.transform).sizeDelta = viewportSize;

            var viewportObject = new GameObject("Viewport", typeof(RectTransform));
            viewportObject.transform.SetParent(scrollObject.transform, false);
            var viewport = (RectTransform)viewportObject.transform;
            viewport.sizeDelta = viewportSize;

            var contentObject = new GameObject("Content", typeof(RectTransform));
            contentObject.transform.SetParent(scrollObject.transform, false);
            _content = (RectTransform)contentObject.transform;
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(0f, 1f);
            _content.pivot = new Vector2(0f, 1f);
            _content.sizeDelta = new Vector2(viewportSize.x, 0f);
            _content.anchoredPosition = Vector2.zero;

            var scroll = scrollObject.GetComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = _content;
            scroll.horizontal = false;
            scroll.vertical = true;

            _list = contentObject.AddComponent<UGUIListView>();
            _list.Virtualize = true;
            _list.ItemSize = new Vector2(viewportSize.x, 50f);
            _list.Spacing = Vector2.zero;
            _list.ViewportHeight = -1f;
            return _list;
        }

        /// <summary>
        /// 统计内容节点下处于激活状态的子物体数量（含未登记的不游离节点）。
        /// </summary>
        /// <returns>激活子物体数。</returns>
        private int CountActiveChildren()
        {
            var active = 0;
            for (var i = 0; i < _content.childCount; i++)
            {
                if (_content.GetChild(i).gameObject.activeSelf)
                {
                    active++;
                }
            }

            return active;
        }

        /// <summary>
        /// 创建一个模板实例（随根节点一并销毁）。
        /// </summary>
        /// <param name="name">实例名。</param>
        /// <returns>实例变换。</returns>
        private RectTransform NewItem(string name)
        {
            var instance = new GameObject(name, typeof(RectTransform));
            instance.transform.SetParent(_root.transform, false);
            return (RectTransform)instance.transform;
        }
    }

    /// <summary>
    /// 分页测试条目。
    /// </summary>
    internal sealed class PagedItem : IUIListItem
    {
        /// <summary>
        /// 构造条目。
        /// </summary>
        /// <param name="itemId">稳定键。</param>
        public PagedItem(string itemId)
        {
            ItemId = itemId;
        }

        /// <inheritdoc />
        public string ItemId { get; }

        /// <inheritdoc />
        public string TemplateId => null;
    }

    /// <summary>
    /// 按固定页大小与页数返回数据的内存分页源。
    /// </summary>
    internal sealed class PagedSource : IUIPageSource<PagedItem>
    {
        /// <summary>每页条数。</summary>
        private readonly int _pageSize;

        /// <summary>总页数。</summary>
        private readonly int _pages;

        /// <summary>已服务的页数。</summary>
        private int _served;

        /// <summary>
        /// 构造分页源。
        /// </summary>
        /// <param name="pageSize">每页条数。</param>
        /// <param name="pages">总页数。</param>
        public PagedSource(int pageSize, int pages)
        {
            _pageSize = pageSize;
            _pages = pages;
        }

        /// <summary>获取数据源被请求的次数。</summary>
        public int Calls { get; private set; }

        /// <inheritdoc />
        public UniTask<UIPageResult<PagedItem>> LoadPageAsync(string cursor, int pageSize, CancellationToken ct)
        {
            Calls++;
            if (_served >= _pages)
            {
                return UniTask.FromResult(new UIPageResult<PagedItem>(Array.Empty<PagedItem>(), null, false));
            }

            ct.ThrowIfCancellationRequested();
            var start = _served * _pageSize;
            _served++;
            var items = new List<PagedItem>(_pageSize);
            for (var i = 0; i < _pageSize; i++)
            {
                items.Add(new PagedItem("id" + (start + i)));
            }

            var hasMore = _served < _pages;
            return UniTask.FromResult(new UIPageResult<PagedItem>(items, hasMore ? "c" + _served : null, hasMore));
        }
    }
}
