using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Widgets;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Widgets
{
    /// <summary>
    /// 页签容器契约：懒加载、切换激活、KeepAlive、缓存上限淘汰与父销毁级联。
    /// </summary>
    public sealed class UITabWidgetTests
    {
        /// <summary>
        /// 原名：首次选择_懒加载并激活_未选页不创建
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator FirstSelect_LazyLoadsAndActivates_UnselectedNotCreated() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root");
            var tab = await tree.CreateAsync<UITabWidget>(new UIWidgetLoadRequest("tabs", "Assets/Tabs.prefab"));
            var pages = new List<ProbeWidget>();
            tab.AddTab(NewTab("a", pages));
            tab.AddTab(NewTab("b", pages));

            Assert.AreEqual(0, tab.LoadedTabCount, "未选择前不得创建内容页。");

            var content = (ProbeWidget)await tab.SelectAsync("a");

            Assert.AreSame(pages[0], content);
            Assert.AreEqual(1, tab.LoadedTabCount);
            Assert.AreEqual("a", tab.ActiveTabId);
            Assert.IsTrue(content.IsActive);
            Assert.AreEqual(1, content.CreatedCount);
        });

        /// <summary>
        /// 原名：KeepAlive为假_超出缓存上限_淘汰最久未用并销毁
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator KeepAliveFalse_CacheLimitExceeded_EvictsLeastRecentlyUsed() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root");
            var tab = await tree.CreateAsync<UITabWidget>(new UIWidgetLoadRequest("tabs", "Assets/Tabs.prefab"));
            tab.MaxCachedTabs = 1;
            var pages = new List<ProbeWidget>();
            tab.AddTab(NewTab("a", pages, keepAlive: false));
            tab.AddTab(NewTab("b", pages, keepAlive: false));
            tab.AddTab(NewTab("c", pages, keepAlive: false));

            var pageA = (ProbeWidget)await tab.SelectAsync("a");
            var pageB = (ProbeWidget)await tab.SelectAsync("b");
            Assert.AreEqual(0, pageA.DisposedCount, "缓存未超限时不得销毁。");

            await tab.SelectAsync("c");

            Assert.AreEqual(1, pageA.DisposedCount, "最久未用的缓存页必须被淘汰销毁。");
            Assert.AreEqual(0, pageB.DisposedCount, "较新的缓存页必须保留。");
            Assert.AreEqual(2, tab.LoadedTabCount);
        });

        /// <summary>
        /// 原名：选择中容器销毁_结果按取消收口_迟到页销毁
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator ContainerDisposedDuringSelect_CancelsAndDestroysLatePage() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var gate = new UniTaskCompletionSource<IUIWidgetView>();
            var pageGateArmed = false;
            host.Handler = (request, ct) =>
            {
                if (request.TemplateId == "page-a")
                {
                    pageGateArmed = true;
                    return gate.Task;
                }

                return UniTask.FromResult<IUIWidgetView>(host.NewView(request));
            };

            var tree = new UIWidgetTree(host, "mount-root");
            var tab = await tree.CreateAsync<UITabWidget>(new UIWidgetLoadRequest("tabs", "Assets/Tabs.prefab"));
            var pages = new List<ProbeWidget>();
            tab.AddTab(NewTab("a", pages));

            var pending = tab.SelectAsync("a");
            await UniTask.Yield();
            Assert.IsTrue(pageGateArmed, "选择必须先进入装载。");
            tab.Dispose();

            var lateView = new FakeWidgetView("page-a");
            gate.TrySetResult(lateView);

            var canceled = false;
            try
            {
                await pending;
            }
            catch (System.OperationCanceledException)
            {
                canceled = true;
            }

            Assert.IsTrue(canceled, "容器销毁后选择必须按取消收口。");
            Assert.IsTrue(lateView.IsDestroyed, "迟到内容页必须被销毁。");
        });

        /// <summary>
        /// 构造一个页签定义，内容工厂把实例登记到共享列表。
        /// </summary>
        /// <param name="tabId">页签标识。</param>
        /// <param name="pages">内容页收集列表。</param>
        /// <param name="keepAlive">是否常驻。</param>
        /// <returns>页签定义。</returns>
        private static UITabDefinition NewTab(string tabId, List<ProbeWidget> pages, bool keepAlive = true)
        {
            return new UITabDefinition(tabId,
                new UIWidgetLoadRequest("page-" + tabId, "Assets/" + tabId + ".prefab"),
                () =>
                {
                    var page = new ProbeWidget();
                    pages.Add(page);
                    return page;
                }, keepAlive);
        }
    }
}
