using System.Collections;
using FairyGUI;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Plugin.FairyGUI.Controls;
using UnityEngine.TestTools;

namespace Moirai.Plugin.FairyGUI.Tests.PlayMode
{
    /// <summary>
    /// FairyGUI 列表桥：模板注册契约、状态视图与条目查询边界（Tier-2）。
    /// </summary>
    /// <remarks>
    /// 虚拟列表的实例回收由 GList 按视口调度，需要包内可滚动列表资源；
    /// 该读数随业务试点（Samples/Inventory）验收，本套件只锁定不依赖资源的契约与失败路径。
    /// </remarks>
    public sealed class FairyGUIListViewTests
    {
        [UnityTest]
        public IEnumerator 模板注册_空标识或空URL_抛InvalidRequest()
        {
            var list = new GList();
            var adapter = new FairyGUIListView(list);
            try
            {
                var emptyId = Assert.Throws<UIException>(() => adapter.RegisterTemplate(null, "ui://Pkg/Item"));
                Assert.AreEqual(EUIErrorCode.InvalidRequest, emptyId.ErrorCode);

                var emptyUrl = Assert.Throws<UIException>(() => adapter.RegisterTemplate("default", " "));
                Assert.AreEqual(EUIErrorCode.InvalidRequest, emptyUrl.ErrorCode);
            }
            finally
            {
                list.Dispose();
            }

            yield break;
        }

        [UnityTest]
        public IEnumerator 状态视图_按状态互斥切换()
        {
            var list = new GList();
            var adapter = new FairyGUIListView(list);
            var empty = new GComponent();
            var noMore = new GComponent();
            try
            {
                adapter.SetStateView(EUIListState.Empty, empty);
                adapter.SetStateView(EUIListState.NoMoreData, noMore);

                adapter.SetState(EUIListState.Empty);

                Assert.IsTrue(empty.visible);
                Assert.IsFalse(noMore.visible);

                adapter.SetState(EUIListState.NoMoreData);

                Assert.IsFalse(empty.visible);
                Assert.IsTrue(noMore.visible);
            }
            finally
            {
                empty.Dispose();
                noMore.Dispose();
                list.Dispose();
            }

            yield break;
        }

        [UnityTest]
        public IEnumerator 条目查询_未物化或越界_返回空()
        {
            var list = new GList();
            var adapter = new FairyGUIListView(list);
            try
            {
                Assert.IsTrue(adapter.Virtualize, "默认按虚拟列表模式工作。");
                Assert.AreEqual(0, adapter.ItemCount);
                Assert.AreEqual(0, adapter.ActiveItemCount);
                Assert.IsNull(adapter.GetItemRoot(0));
                Assert.IsNull(adapter.GetItemRoot(-1));
            }
            finally
            {
                list.Dispose();
            }

            yield break;
        }
    }
}
