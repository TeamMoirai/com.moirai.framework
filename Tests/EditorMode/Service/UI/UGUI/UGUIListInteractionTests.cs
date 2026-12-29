using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Lists;
using Moirai.Atropos.UI.UGUI.Controls;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.Tests.EditorMode.UGUI
{
    /// <summary>
    /// 列表交互组件：拖拽排序的裁决/回滚与下拉刷新的阈值/归位。
    /// </summary>
    public sealed class UGUIListInteractionTests
    {
        private GameObject _root;
        private RectTransform _content;
        private UGUIListView _list;
        private ScrollRect _scroll;

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                UnityEngine.Object.DestroyImmediate(_root);
                _root = null;
            }

            _content = null;
            _list = null;
            _scroll = null;
        }

        /// <summary>
        /// 原名：拖拽_裁决拒绝_不提交且回滚位置
        /// </summary>
        [Test]
        public void Drag_Rejected_DoesNotCommitAndRollsBackPosition()
        {
            var reorder = CreateReorder(out var list);
            var committed = 0;
            UIListReorderRequest captured = default;
            var cancelled = 0;
            reorder.ReorderHandler = new RejectHandler();
            reorder.onReorderCommitted += request =>
            {
                committed++;
                captured = request;
            };
            reorder.onReorderCancelled += () => cancelled++;

            reorder.BeginDrag(0, new Vector2(10f, -10f));
            reorder.DragTo(new Vector2(10f, -110f));
            reorder.CommitDrag();

            Assert.AreEqual(0, committed, "拒绝时不得触发提交。");
            Assert.AreEqual(1, cancelled, "拒绝时触发一次取消。");
            Assert.AreEqual(0, captured.FromIndex);
            Assert.IsFalse(reorder.IsDragging);
            Assert.AreEqual(0f, ((RectTransform)list.GetItemRoot(0)).anchoredPosition.y, 0.01f, "视觉必须回滚。");
        }

        /// <summary>
        /// 原名：拖拽_裁决允许_只提交一次目标索引
        /// </summary>
        [Test]
        public void Drag_Accepted_CommitsTargetIndexOnce()
        {
            var reorder = CreateReorder(out var list);
            UIListReorderRequest captured = default;
            var committed = 0;
            reorder.ReorderHandler = new AcceptHandler();
            reorder.ItemIdResolver = index => "id" + index;
            reorder.onReorderCommitted += request =>
            {
                committed++;
                captured = request;
            };

            reorder.BeginDrag(0, new Vector2(10f, -10f));
            reorder.DragTo(new Vector2(10f, -110f));
            reorder.CommitDrag();

            Assert.AreEqual(1, committed);
            Assert.AreEqual(0, captured.FromIndex);
            Assert.AreEqual(2, captured.ToIndex);
            Assert.AreEqual("id0", captured.ItemId);
        }

        /// <summary>
        /// 原名：下拉_超过阈值_触发一次刷新
        /// </summary>
        [Test]
        public void Pull_ExceedsThreshold_TriggersRefreshOnce()
        {
            var pull = CreatePull();
            var fired = 0;
            pull.onRefreshRequested += () => fired++;
            pull.PullThreshold = 80f;
            pull.Resistance = 1f;

            pull.BeginPull();
            pull.Accumulate(120f);

            Assert.IsTrue(pull.Release());
            Assert.AreEqual(1, fired);
            Assert.AreEqual(0f, _content.anchoredPosition.y, 0.01f);
        }

        /// <summary>
        /// 构造带滚动视图的列表并挂拖拽组件。
        /// </summary>
        /// <param name="list">列表。</param>
        /// <returns>拖拽组件。</returns>
        private UGUIListDragReorder CreateReorder(out UGUIListView list)
        {
            list = CreateList();
            var reorder = _root.GetComponentInChildren<ScrollRect>().gameObject
                .AddComponent<UGUIListDragReorder>();
            reorder.List = list;
            return reorder;
        }

        /// <summary>
        /// 构造带滚动视图的列表并挂下拉刷新组件。
        /// </summary>
        /// <returns>下拉刷新组件。</returns>
        private UGUIListPullRefresh CreatePull()
        {
            CreateList();
            var pull = _scroll.gameObject.AddComponent<UGUIListPullRefresh>();
            pull.Resistance = 1f;
            return pull;
        }

        /// <summary>
        /// 构造 ScrollRect + Viewport + Content(列表)。
        /// </summary>
        /// <returns>列表。</returns>
        private UGUIListView CreateList()
        {
            _root = new GameObject("ListRoot", typeof(RectTransform));
            var scrollObject = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
            scrollObject.transform.SetParent(_root.transform, false);
            var scrollRect = (RectTransform)scrollObject.transform;
            scrollRect.sizeDelta = new Vector2(200f, 200f);

            var viewportObject = new GameObject("Viewport", typeof(RectTransform));
            viewportObject.transform.SetParent(scrollObject.transform, false);
            var viewport = (RectTransform)viewportObject.transform;
            viewport.sizeDelta = new Vector2(200f, 200f);

            var contentObject = new GameObject("Content", typeof(RectTransform));
            contentObject.transform.SetParent(scrollObject.transform, false);
            _content = (RectTransform)contentObject.transform;
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(0f, 1f);
            _content.pivot = new Vector2(0f, 1f);
            _content.sizeDelta = new Vector2(200f, 0f);
            _content.anchoredPosition = Vector2.zero;

            _scroll = scrollObject.GetComponent<ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.content = _content;
            _scroll.horizontal = false;
            _scroll.vertical = true;

            _list = contentObject.AddComponent<UGUIListView>();
            _list.Virtualize = true;
            _list.ItemSize = new Vector2(200f, 50f);
            _list.Spacing = Vector2.zero;
            _list.ViewportHeight = 200f;
            _list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, () =>
            {
                var item = new GameObject("Item", typeof(RectTransform));
                return (RectTransform)item.transform;
            });
            _list.SetItemCount(10);
            return _list;
        }

        /// <summary>
        /// 拒绝全部排序。
        /// </summary>
        private sealed class RejectHandler : IUIListReorderHandler
        {
            /// <inheritdoc />
            public bool CanReorder(UIListReorderRequest request) => false;
        }

        /// <summary>
        /// 允许全部排序。
        /// </summary>
        private sealed class AcceptHandler : IUIListReorderHandler
        {
            /// <inheritdoc />
            public bool CanReorder(UIListReorderRequest request) => true;
        }
    }
}
