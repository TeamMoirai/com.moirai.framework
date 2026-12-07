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
        [UnityTest]
        public System.Collections.IEnumerator 首次选择_懒加载并激活_未选页不创建() => UniTask.ToCoroutine(async () =>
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

        [UnityTest]
        public System.Collections.IEnumerator 切换页签_旧页停用新页激活() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root");
            var tab = await tree.CreateAsync<UITabWidget>(new UIWidgetLoadRequest("tabs", "Assets/Tabs.prefab"));
            var pages = new List<ProbeWidget>();
            tab.AddTab(NewTab("a", pages));
            tab.AddTab(NewTab("b", pages));
            var first = (ProbeWidget)await tab.SelectAsync("a");

            var second = (ProbeWidget)await tab.SelectAsync("b");

            Assert.IsFalse(first.IsActive, "旧页必须停用。");
            Assert.IsTrue(second.IsActive, "新页必须激活。");
            Assert.AreEqual(1, first.DeactivatedCount);
            Assert.AreEqual(1, second.ActivatedCount);
            Assert.AreEqual("b", tab.ActiveTabId);
            Assert.AreEqual(2, tab.LoadedTabCount);
        });

        [UnityTest]
        public System.Collections.IEnumerator KeepAlive为真_重复切回_复用实例不重建() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root");
            var tab = await tree.CreateAsync<UITabWidget>(new UIWidgetLoadRequest("tabs", "Assets/Tabs.prefab"));
            var pages = new List<ProbeWidget>();
            tab.AddTab(NewTab("a", pages, keepAlive: true));
            tab.AddTab(NewTab("b", pages, keepAlive: true));
            var first = (ProbeWidget)await tab.SelectAsync("a");
            await tab.SelectAsync("b");
            var createCount = host.CreateCount;

            var again = (ProbeWidget)await tab.SelectAsync("a");

            Assert.AreSame(first, again, "常驻页必须复用同一实例。");
            Assert.AreEqual(createCount, host.CreateCount, "切回常驻页不得重新装载。");
            Assert.AreEqual(2, tab.LoadedTabCount);
            Assert.AreEqual(1, first.CreatedCount);
        });

        [UnityTest]
        public System.Collections.IEnumerator KeepAlive为假_超出缓存上限_淘汰最久未用并销毁() => UniTask.ToCoroutine(async () =>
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

        [UnityTest]
        public System.Collections.IEnumerator 容器销毁_已加载内容页全部级联销毁() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root");
            var tab = await tree.CreateAsync<UITabWidget>(new UIWidgetLoadRequest("tabs", "Assets/Tabs.prefab"));
            var pages = new List<ProbeWidget>();
            tab.AddTab(NewTab("a", pages));
            tab.AddTab(NewTab("b", pages));
            var pageA = (ProbeWidget)await tab.SelectAsync("a");
            var pageB = (ProbeWidget)await tab.SelectAsync("b");

            tab.Dispose();

            Assert.AreEqual(1, pageA.DisposedCount);
            Assert.AreEqual(1, pageB.DisposedCount);
            Assert.IsNull(tab.ActiveTabId);
            Assert.AreEqual(0, tab.LoadedTabCount);
        });

        [UnityTest]
        public System.Collections.IEnumerator 选择中容器销毁_结果按取消收口_迟到页销毁() => UniTask.ToCoroutine(async () =>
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

        [UnityTest]
        public System.Collections.IEnumerator 未登记页签_选择抛InvalidRequest() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root");
            var tab = await tree.CreateAsync<UITabWidget>(new UIWidgetLoadRequest("tabs", "Assets/Tabs.prefab"));

            var thrown = false;
            try
            {
                await tab.SelectAsync("missing");
            }
            catch (UIException exception)
            {
                thrown = exception.ErrorCode == EUIErrorCode.InvalidRequest;
            }

            Assert.IsTrue(thrown);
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
