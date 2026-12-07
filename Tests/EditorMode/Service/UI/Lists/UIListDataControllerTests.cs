using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Lists;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Lists
{
    /// <summary>
    /// 列表数据控制器契约：分页去重/版本丢弃、状态机、令牌失效与取消收口。
    /// </summary>
    public sealed class UIListDataControllerTests
    {
        [UnityTest]
        public System.Collections.IEnumerator 刷新_推进版本并载入首页_状态从InitialLoading到Loaded() => UniTask.ToCoroutine(async () =>
        {
            var source = new FakePageSource
            {
                Handler = (cursor, size, ct) => UniTask.FromResult(Page("c2", true, "a", "b"))
            };
            var controller = new UIListDataController<PageItem>(source, pageSize: 2);

            var states = new List<EUIListState>();
            controller.onStateChanged += states.Add;
            var ok = await controller.RefreshAsync();

            Assert.IsTrue(ok);
            Assert.AreEqual(2, controller.Items.Count);
            Assert.AreEqual(1, controller.Version);
            Assert.IsTrue(controller.HasMore);
            Assert.AreEqual(EUIListState.Loaded, controller.State);
            CollectionAssert.AreEqual(new[] { EUIListState.InitialLoading, EUIListState.Loaded }, states);
            Assert.AreEqual(1, source.Cursors.Count);
            Assert.IsNull(source.Cursors[0], "首屏游标必须为空。");
        });

        [UnityTest]
        public System.Collections.IEnumerator 加载更多_并发调用只请求一次_跨页重复条目被去重() => UniTask.ToCoroutine(async () =>
        {
            var gate = new UniTaskCompletionSource<UIPageResult<PageItem>>();
            var source = new FakePageSource
            {
                Handler = (cursor, size, ct) =>
                {
                    if (cursor == null)
                    {
                        return UniTask.FromResult(Page("c2", true, "a", "b"));
                    }

                    return gate.Task;
                }
            };
            var controller = new UIListDataController<PageItem>(source, pageSize: 2);
            await controller.RefreshAsync();

            var first = controller.LoadMoreAsync();
            var second = controller.LoadMoreAsync();
            Assert.IsFalse(await second, "并发加载更多必须被去重。");
            gate.TrySetResult(new UIPageResult<PageItem>(
                new[] { new PageItem("b"), new PageItem("c") }, "c3", true));

            Assert.IsTrue(await first);
            Assert.AreEqual(3, controller.Items.Count, "重复稳定键只保留一份。");
            Assert.AreEqual(2, source.Cursors.Count);
        });

        [UnityTest]
        public System.Collections.IEnumerator 刷新后旧分页结果_按版本丢弃且不追加() => UniTask.ToCoroutine(async () =>
        {
            var gate = new UniTaskCompletionSource<UIPageResult<PageItem>>();
            var source = new FakePageSource
            {
                Handler = (cursor, size, ct) =>
                {
                    if (cursor == null)
                    {
                        return UniTask.FromResult(Page("c2", true, "a", "b"));
                    }

                    return gate.Task;
                }
            };
            var controller = new UIListDataController<PageItem>(source, pageSize: 2);
            await controller.RefreshAsync();

            var staleLoad = controller.LoadMoreAsync();
            await controller.RefreshAsync();
            gate.TrySetResult(Page("c9", true, "x", "y"));

            Assert.IsFalse(await staleLoad, "旧分页结果必须丢弃。");
            CollectionAssert.AreEqual(new[] { "a", "b" }, CurrentIds(controller));
        });

        [UnityTest]
        public System.Collections.IEnumerator 加载更多失败_状态LoadMoreError_重试成功() => UniTask.ToCoroutine(async () =>
        {
            var attempts = 0;
            var source = new FakePageSource
            {
                Handler = (cursor, size, ct) =>
                {
                    if (cursor == null)
                    {
                        return UniTask.FromResult(Page("c2", true, "a", "b"));
                    }

                    attempts++;
                    if (attempts == 1)
                    {
                        throw new UIException(EUIErrorCode.LoadFailed, "下一页失败。");
                    }

                    return UniTask.FromResult(new UIPageResult<PageItem>(
                        new[] { new PageItem("c") }, null, false));
                }
            };
            var controller = new UIListDataController<PageItem>(source, pageSize: 2);
            await controller.RefreshAsync();

            Assert.IsFalse(await controller.LoadMoreAsync());
            Assert.AreEqual(EUIListState.LoadMoreError, controller.State);
            Assert.AreEqual(2, controller.Items.Count, "失败不得清空已有数据。");

            Assert.IsTrue(await controller.RetryAsync());
            Assert.AreEqual(3, controller.Items.Count);
            Assert.AreEqual(EUIListState.NoMoreData, controller.State);
        });

        [UnityTest]
        public System.Collections.IEnumerator 首载失败_状态Error_重试重新刷新() => UniTask.ToCoroutine(async () =>
        {
            var attempts = 0;
            var source = new FakePageSource
            {
                Handler = (cursor, size, ct) =>
                {
                    attempts++;
                    if (attempts == 1)
                    {
                        throw new UIException(EUIErrorCode.LoadFailed, "首载失败。");
                    }

                    return UniTask.FromResult(new UIPageResult<PageItem>(new[] { new PageItem("a") }, null, false));
                }
            };
            var controller = new UIListDataController<PageItem>(source, pageSize: 10);

            Assert.IsFalse(await controller.RefreshAsync());
            Assert.AreEqual(EUIListState.Error, controller.State);
            Assert.AreEqual(0, controller.Items.Count);

            Assert.IsTrue(await controller.RetryAsync());
            Assert.AreEqual(1, controller.Items.Count);
            Assert.AreEqual(EUIListState.NoMoreData, controller.State);
        });

        [UnityTest]
        public System.Collections.IEnumerator 快速滚动旧Item返回_条目令牌失效不覆盖新数据() => UniTask.ToCoroutine(async () =>
        {
            var source = new FakePageSource
            {
                Handler = (cursor, size, ct) => UniTask.FromResult(
                    new UIPageResult<PageItem>(new[] { new PageItem("a"), new PageItem("b") }, null, false))
            };
            var controller = new UIListDataController<PageItem>(source, pageSize: 10);
            await controller.RefreshAsync();

            var token = controller.GetToken(0);
            Assert.IsTrue(controller.IsTokenCurrent(token));

            // 滚动复用：同一槽位换成另一条数据。
            controller.Items[0] = new PageItem("z");

            Assert.IsFalse(controller.IsTokenCurrent(token),
                "槽位数据变化后，旧条目的异步结果必须被丢弃。");
            Assert.IsTrue(controller.IsTokenCurrent(controller.GetToken(0)));
        });

        [UnityTest]
        public System.Collections.IEnumerator 无更多_状态NoMoreData且不再请求() => UniTask.ToCoroutine(async () =>
        {
            var source = new FakePageSource
            {
                Handler = (cursor, size, ct) => UniTask.FromResult(
                    new UIPageResult<PageItem>(new[] { new PageItem("a") }, null, false))
            };
            var controller = new UIListDataController<PageItem>(source, pageSize: 10);
            await controller.RefreshAsync();

            Assert.AreEqual(EUIListState.NoMoreData, controller.State);
            Assert.IsFalse(await controller.LoadMoreAsync());
            Assert.AreEqual(1, source.Cursors.Count);
            Assert.AreEqual(1, controller.Items.Count);
        });

        [UnityTest]
        public System.Collections.IEnumerator 刷新取消_按取消收口且不抛异常() => UniTask.ToCoroutine(async () =>
        {
            var source = new FakePageSource
            {
                Handler = (cursor, size, ct) => throw new OperationCanceledException()
            };
            var controller = new UIListDataController<PageItem>(source, pageSize: 10);

            var canceled = false;
            try
            {
                canceled = !await controller.RefreshAsync();
            }
            catch (OperationCanceledException)
            {
                Assert.Fail("控制器必须把取消收口为假，而不是向调用方抛出。");
            }

            Assert.IsTrue(canceled);
            Assert.AreEqual(EUIListState.Empty, controller.State);
        });

        [UnityTest]
        public System.Collections.IEnumerator 模板选择_数据契约与选择器_默认回退() => UniTask.ToCoroutine(async () =>
        {
            var source = new FakePageSource
            {
                Handler = (cursor, size, ct) => UniTask.FromResult(new UIPageResult<PageItem>(
                    new[] { new PageItem("a", "wide"), new PageItem("b"), new PageItem("c", "comp") }, null, false))
            };
            var controller = new UIListDataController<PageItem>(source, pageSize: 10);
            await controller.RefreshAsync();

            Assert.AreEqual("wide", controller.GetTemplateId(0));
            Assert.AreEqual(UIListDefaults.DEFAULT_TEMPLATE_ID, controller.GetTemplateId(1));
            Assert.AreEqual("comp", controller.GetTemplateId(2));
        });

        [UnityTest]
        public System.Collections.IEnumerator 刷新_取消上一次在途请求令牌() => UniTask.ToCoroutine(async () =>
        {
            var gates = new List<UniTaskCompletionSource<UIPageResult<PageItem>>>();
            var tokens = new List<CancellationToken>();
            var source = new FakePageSource
            {
                Handler = (cursor, size, ct) =>
                {
                    var gate = new UniTaskCompletionSource<UIPageResult<PageItem>>();
                    gates.Add(gate);
                    tokens.Add(ct);
                    return gate.Task;
                }
            };
            var controller = new UIListDataController<PageItem>(source, pageSize: 2);

            var first = controller.RefreshAsync();
            var second = controller.RefreshAsync();

            Assert.AreEqual(2, tokens.Count);
            Assert.IsTrue(tokens[0].IsCancellationRequested, "新刷新必须取消旧刷新的令牌。");
            Assert.IsFalse(tokens[1].IsCancellationRequested);

            gates[0].TrySetResult(Page("c2", true, "a"));
            Assert.IsFalse(await first, "被取代的刷新结果必须丢弃。");

            gates[1].TrySetResult(Page("c2", true, "b"));
            Assert.IsTrue(await second);
            CollectionAssert.AreEqual(new[] { "b" }, CurrentIds(controller));
        });

        [UnityTest]
        public System.Collections.IEnumerator 销毁_取消在途分页请求且不回填() => UniTask.ToCoroutine(async () =>
        {
            var gate = new UniTaskCompletionSource<UIPageResult<PageItem>>();
            var pageToken = CancellationToken.None;
            var source = new FakePageSource
            {
                Handler = (cursor, size, ct) =>
                {
                    if (cursor == null)
                    {
                        return UniTask.FromResult(Page("c2", true, "a", "b"));
                    }

                    pageToken = ct;
                    ct.Register(() => gate.TrySetCanceled());
                    return gate.Task;
                }
            };
            var controller = new UIListDataController<PageItem>(source, pageSize: 2);
            await controller.RefreshAsync();

            var pending = controller.LoadMoreAsync();
            controller.Dispose();

            Assert.IsTrue(pageToken.IsCancellationRequested, "销毁必须取消在途分页请求。");
            Assert.IsFalse(await pending, "销毁后迟到的分页结果必须丢弃。");
            Assert.AreEqual(0, controller.Items.Count, "销毁清空数据集合。");
        });

        /// <summary>
        /// 构造一页结果。
        /// </summary>
        /// <param name="cursor">下一页游标。</param>
        /// <param name="hasMore">是否还有更多。</param>
        /// <param name="ids">条目键。</param>
        /// <returns>页结果。</returns>
        private static UIPageResult<PageItem> Page(string cursor, bool hasMore, params string[] ids)
        {
            var items = new List<PageItem>(ids.Length);
            for (var i = 0; i < ids.Length; i++)
            {
                items.Add(new PageItem(ids[i]));
            }

            return new UIPageResult<PageItem>(items, cursor, hasMore);
        }

        /// <summary>
        /// 取当前集合键序列。
        /// </summary>
        /// <param name="controller">控制器。</param>
        /// <returns>键数组。</returns>
        private static string[] CurrentIds(UIListDataController<PageItem> controller)
        {
            var ids = new string[controller.Items.Count];
            for (var i = 0; i < ids.Length; i++)
            {
                ids[i] = controller.Items[i].ItemId;
            }

            return ids;
        }
    }

    /// <summary>
    /// 可分页测试条目。
    /// </summary>
    internal sealed class PageItem : IUIListItem
    {
        /// <summary>
        /// 构造条目。
        /// </summary>
        /// <param name="itemId">稳定键。</param>
        /// <param name="templateId">模板标识。</param>
        public PageItem(string itemId, string templateId = null)
        {
            ItemId = itemId;
            TemplateId = templateId;
        }

        /// <inheritdoc />
        public string ItemId { get; }

        /// <inheritdoc />
        public string TemplateId { get; }
    }

    /// <summary>
    /// 可注入行为的假分页源。
    /// </summary>
    internal sealed class FakePageSource : IUIPageSource<PageItem>
    {
        /// <summary>收到过的游标序列。</summary>
        public readonly List<string> Cursors = new List<string>();

        /// <summary>装载钩子。</summary>
        public Func<string, int, CancellationToken, UniTask<UIPageResult<PageItem>>> Handler;

        /// <inheritdoc />
        public UniTask<UIPageResult<PageItem>> LoadPageAsync(string cursor, int pageSize, CancellationToken ct)
        {
            Cursors.Add(cursor);
            if (Handler == null)
            {
                return UniTask.FromResult(new UIPageResult<PageItem>(Array.Empty<PageItem>(), null, false));
            }

            return Handler(cursor, pageSize, ct);
        }
    }
}
