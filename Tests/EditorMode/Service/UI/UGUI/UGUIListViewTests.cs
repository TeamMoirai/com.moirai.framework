using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Lists;
using Moirai.Atropos.UI.UGUI.Controls;
using UnityEngine;

namespace Moirai.Atropos.UI.Tests.EditorMode.UGUI
{
    /// <summary>
    /// UGUI 列表虚拟化契约：可见区间回收、多模板、网格尺寸、状态视图与旧水位兼容。
    /// </summary>
    public sealed class UGUIListViewTests
    {
        private GameObject _listObject;

        [TearDown]
        public void TearDown()
        {
            if (_listObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_listObject);
                _listObject = null;
            }
        }

        [Test]
        public void 虚拟化_滚动只重排可见项_实例复用不重建()
        {
            var list = CreateList(viewportHeight: 50f);
            var created = 0;
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, Factory("Item", () => created++));
            var rect = (RectTransform)list.transform;
            rect.anchoredPosition = new Vector2(0f, -100f);

            list.SetItemCount(100);

            Assert.AreEqual(3, list.ActiveItemCount);
            Assert.AreEqual(3, created);
            Assert.IsNotNull(list.GetItemRoot(1));
            Assert.IsNull(list.GetItemRoot(0));

            rect.anchoredPosition = new Vector2(0f, -200f);
            list.RefreshVisible();

            Assert.AreEqual(3, created, "滚动到同样行数区间必须复用实例。");
            Assert.IsNull(list.GetItemRoot(1));
            Assert.IsNotNull(list.GetItemRoot(3));
        }

        [Test]
        public void 多模板_按选择器分桶创建_同一索引模板切换即重建()
        {
            var list = CreateList(viewportHeight: 1000f);
            var createdA = 0;
            var createdB = 0;
            list.RegisterTemplate("a", Factory("A", () => createdA++));
            list.RegisterTemplate("b", Factory("B", () => createdB++));
            var useB = false;
            list.TemplateSelector = index => useB ? "b" : index % 2 == 0 ? "a" : "b";

            list.SetItemCount(4);

            Assert.AreEqual("A", ((RectTransform)list.GetItemRoot(0)).name);
            Assert.AreEqual("B", ((RectTransform)list.GetItemRoot(1)).name);
            Assert.AreEqual(2, createdA);
            Assert.AreEqual(2, createdB);

            useB = true;
            list.Relayout();

            Assert.AreEqual("B", ((RectTransform)list.GetItemRoot(0)).name, "模板变化必须重建该索引实例。");
            Assert.AreEqual(4, createdB);
        }

        [Test]
        public void 网格_列数决定内容高度与单元格位置()
        {
            var list = CreateList(viewportHeight: 1000f);
            list.Columns = 2;
            list.ItemSize = new Vector2(50f, 40f);
            list.Spacing = new Vector2(5f, 5f);
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, Factory("Cell"));

            list.SetItemCount(5);

            var rect = (RectTransform)list.transform;
            Assert.AreEqual(130f, rect.sizeDelta.y, "3 行 × 40 + 2 × 5 间距。");
            var third = (RectTransform)list.GetItemRoot(3);
            Assert.AreEqual(55f, third.anchoredPosition.x, 0.01f);
            Assert.AreEqual(-45f, third.anchoredPosition.y, 0.01f);
        }

        [Test]
        public void 状态视图_按状态切换且互斥()
        {
            var list = CreateList(viewportHeight: 100f);
            var empty = new GameObject("Empty");
            var more = new GameObject("LoadingMore");
            try
            {
                list.SetStateView(EUIListState.Empty, empty);
                list.SetStateView(EUIListState.LoadingMore, more);

                list.SetState(EUIListState.Empty);
                Assert.IsTrue(empty.activeSelf);
                Assert.IsFalse(more.activeSelf);

                list.SetState(EUIListState.LoadingMore);
                Assert.IsFalse(empty.activeSelf);
                Assert.IsTrue(more.activeSelf);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(empty);
                UnityEngine.Object.DestroyImmediate(more);
            }
        }

        [Test]
        public void 旧模式_水位语义保持不变()
        {
            var list = CreateList(viewportHeight: -1f);
            list.Virtualize = false;

            list.SetItemCount(3);

            Assert.AreEqual(3, list.ItemCount);
            Assert.IsNotNull(list.GetItemRoot(0));
            Assert.IsNotNull(list.GetItemRoot(2));
            Assert.IsNull(list.GetItemRoot(3));
        }

        [Test]
        public void 万条数据_可见实例数有界_内容高度正确()
        {
            var list = CreateList(viewportHeight: 200f);
            var created = 0;
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, Factory("Item", () => created++));

            list.SetItemCount(10000);

            Assert.LessOrEqual(created, 8, "只物化可见区间与缓冲行。");
            Assert.AreEqual(500000f, ((RectTransform)list.transform).sizeDelta.y);

            var rect = (RectTransform)list.transform;
            rect.anchoredPosition = new Vector2(0f, -(500000f - 200f));
            list.RefreshVisible();

            Assert.LessOrEqual(created, 12, "跳到末尾仍保持有界实例数。");
            Assert.IsNotNull(list.GetItemRoot(9999));
        }
        [Test]
        public void 空列表_释放全部可见实例()
        {
            var list = CreateList(viewportHeight: 100f);
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, Factory("Item"));
            list.SetItemCount(20);
            Assert.Greater(list.ActiveItemCount, 0);

            list.SetItemCount(0);

            Assert.AreEqual(0, list.ActiveItemCount);
            Assert.AreEqual(0, list.ItemCount);
        }

        [Test]
        public void 可变行高_单列按行高排布_内容高度为累计和()
        {
            var list = CreateList(viewportHeight: 100f);
            list.ItemHeightProvider = row => row == 0 ? 50f : 100f;
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, Factory("Row"));

            list.SetItemCount(3);

            Assert.AreEqual(250f, ((RectTransform)list.transform).sizeDelta.y, "50 + 100 + 100");
            Assert.AreEqual(-50f, ((RectTransform)list.GetItemRoot(1)).anchoredPosition.y);
            Assert.AreEqual(-150f, ((RectTransform)list.GetItemRoot(2)).anchoredPosition.y);

            var rect = (RectTransform)list.transform;
            rect.anchoredPosition = new Vector2(0f, -150f);
            list.RefreshVisible();

            Assert.IsNull(list.GetItemRoot(0), "滚过首行后必须释放。");
            Assert.IsNotNull(list.GetItemRoot(2));
        }
        [Test]
        public void 可变行高_同数量替换_重算布局与内容高度()
        {
            var list = CreateList(viewportHeight: 100f);
            var rowHeight = 100f;
            list.ItemHeightProvider = _ => rowHeight;
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, Factory("Row"));

            list.SetItemCount(3);
            Assert.AreEqual(300f, ((RectTransform)list.transform).sizeDelta.y);

            rowHeight = 50f;
            list.SetItemCount(3);

            Assert.AreEqual(150f, ((RectTransform)list.transform).sizeDelta.y,
                "同数量替换改变行高时必须重算偏移与内容高度。");
            Assert.AreEqual(-100f, ((RectTransform)list.GetItemRoot(2)).anchoredPosition.y, 0.01f);
        }

        [Test]
        public void 预取_接近末尾触发一次_追加后重新武装()
        {
            var list = CreateList(viewportHeight: 50f);
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, Factory("Item"));
            var fires = 0;
            list.onLoadMoreRequested += () => fires++;

            list.SetItemCount(100);
            Assert.AreEqual(0, fires, "顶部远离末尾，不得触发加载更多。");

            var rect = (RectTransform)list.transform;
            rect.anchoredPosition = new Vector2(0f, -4950f);
            list.RefreshVisible();
            Assert.AreEqual(1, fires, "进入末尾预取范围触发一次。");

            list.RefreshVisible();
            Assert.AreEqual(1, fires, "同一可见区间不得重复触发。");

            list.SetItemCount(120);
            Assert.AreEqual(1, fires, "追加数据后重新武装，但未进入新末尾不得触发。");

            rect.anchoredPosition = new Vector2(0f, -5950f);
            list.RefreshVisible();
            Assert.AreEqual(2, fires, "滚到新末尾再次触发。");
        }

        [Test]
        public void 预取_无视口或远离末尾_不触发()
        {
            var noViewport = CreateList(viewportHeight: -1f);
            noViewport.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, Factory("Item"));
            var fires = 0;
            noViewport.onLoadMoreRequested += () => fires++;

            noViewport.SetItemCount(20);

            Assert.AreEqual(0, fires, "无法解析可见高度时不触发加载更多。");

            UnityEngine.Object.DestroyImmediate(_listObject);
            _listObject = null;

            var list = CreateList(viewportHeight: 100f);
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, Factory("Row"));
            list.PrefetchRowThreshold = 5;
            var farFires = 0;
            list.onLoadMoreRequested += () => farFires++;

            list.SetItemCount(100);

            Assert.AreEqual(0, farFires, "阈值 5 行时顶部不得触发。");
        }

        [Test]
        public void 几何_按内容坐标取条目索引_网格与越界()
        {
            var list = CreateList(viewportHeight: 200f);
            list.Columns = 2;
            list.ItemSize = new Vector2(100f, 50f);
            list.Spacing = Vector2.zero;
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, Factory("Cell"));
            list.SetItemCount(10);

            Assert.AreEqual(0, list.IndexAtContentPoint(new Vector2(10f, -10f)));
            Assert.AreEqual(1, list.IndexAtContentPoint(new Vector2(110f, -10f)));
            Assert.AreEqual(2, list.IndexAtContentPoint(new Vector2(10f, -60f)));
            Assert.AreEqual(5, list.IndexAtContentPoint(new Vector2(110f, -110f)));
            Assert.AreEqual(7, list.IndexAtContentPoint(new Vector2(110f, -160f)));
            Assert.AreEqual(-1, list.IndexAtContentPoint(new Vector2(10f, 10f)), "内容上方不算条目。");
            Assert.AreEqual(-1, list.IndexAtContentPoint(new Vector2(10f, -9999f)), "内容下方不算条目。");

            list.SetItemCount(0);
            Assert.AreEqual(-1, list.IndexAtContentPoint(new Vector2(10f, -10f)));
        }

        [Test]
        public void 拖拽_条目偏移与插入指示器()
        {
            var list = CreateList(viewportHeight: 200f);
            list.RegisterTemplate(UIListDefaults.DEFAULT_TEMPLATE_ID, Factory("Item"));
            var indicator = new GameObject("DropIndicator", typeof(RectTransform));
            var indicatorRect = (RectTransform)indicator.transform;
            indicatorRect.SetParent(list.transform, false);
            list.DropIndicator = indicatorRect;
            list.SetItemCount(10);

            list.SetItemDragOffset(1, new Vector2(0f, -25f));
            Assert.AreEqual(-75f, ((RectTransform)list.GetItemRoot(1)).anchoredPosition.y, 0.01f,
                "拖拽条目必须叠加偏移。");

            list.ClearItemDragOffset();
            Assert.AreEqual(-50f, ((RectTransform)list.GetItemRoot(1)).anchoredPosition.y, 0.01f,
                "清除后回布局位置。");

            list.ShowDropIndicator(3);
            Assert.IsTrue(indicator.activeSelf);
            Assert.AreEqual(-150f, indicatorRect.anchoredPosition.y, 0.01f);

            list.HideDropIndicator();
            Assert.IsFalse(indicator.activeSelf);
            UnityEngine.Object.DestroyImmediate(indicator);
        }

        /// <summary>
        /// 创建带 RectTransform 的列表节点。
        /// </summary>
        /// <param name="viewportHeight">可见高度覆盖。</param>
        /// <returns>列表组件。</returns>
        private UGUIListView CreateList(float viewportHeight)
        {
            _listObject = new GameObject("List", typeof(RectTransform));
            var list = _listObject.AddComponent<UGUIListView>();
            list.Virtualize = true;
            list.ItemSize = new Vector2(100f, 50f);
            list.Spacing = Vector2.zero;
            list.ViewportHeight = viewportHeight;
            return list;
        }

        /// <summary>
        /// 创建模板工厂。
        /// </summary>
        /// <param name="name">实例名。</param>
        /// <param name="onCreated">创建回调。</param>
        /// <returns>模板工厂。</returns>
        private static Func<RectTransform> Factory(string name, Action onCreated = null)
        {
            return () =>
            {
                var instance = new GameObject(name, typeof(RectTransform));
                onCreated?.Invoke();
                return (RectTransform)instance.transform;
            };
        }
    }
}
