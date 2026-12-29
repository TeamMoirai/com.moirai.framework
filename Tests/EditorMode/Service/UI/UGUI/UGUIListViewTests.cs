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

        /// <summary>
        /// 原名：虚拟化_滚动只重排可见项_实例复用不重建
        /// </summary>
        [Test]
        public void Virtualization_Scroll_RearrangesVisibleAndReusesInstances()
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

        /// <summary>
        /// 原名：多模板_按选择器分桶创建_同一索引模板切换即重建
        /// </summary>
        [Test]
        public void MultiTemplate_SelectorBuckets_SameIndexTemplateChangeRebuilds()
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

        /// <summary>
        /// 原名：网格_列数决定内容高度与单元格位置
        /// </summary>
        [Test]
        public void Grid_Columns_DetermineContentHeightAndCellPosition()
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

        /// <summary>
        /// 原名：可变行高_单列按行高排布_内容高度为累计和
        /// </summary>
        [Test]
        public void VariableRowHeight_SingleColumn_LaysOutByHeightAndSumContent()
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
        /// <summary>
        /// 原名：预取_接近末尾触发一次_追加后重新武装
        /// </summary>
        [Test]
        public void Prefetch_NearEnd_TriggersOnceAndRearmsAfterAppend()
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
