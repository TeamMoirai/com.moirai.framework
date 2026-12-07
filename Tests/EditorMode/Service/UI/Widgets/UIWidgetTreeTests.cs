using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Widgets;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.Widgets
{
    /// <summary>
    /// 子 Widget 树契约：挂接、级联销毁、销毁后拒绝创建、迟到视图丢弃与失败重试。
    /// </summary>
    public sealed class UIWidgetTreeTests
    {
        [UnityTest]
        public System.Collections.IEnumerator 创建Widget_挂接视图并回调OnCreated_模板标识透传() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root");

            var widget = await tree.CreateAsync<ProbeWidget>(
                new UIWidgetLoadRequest("slot", "Assets/Slot.prefab"));

            Assert.AreEqual(1, widget.CreatedCount);
            Assert.AreEqual("slot", widget.TemplateId);
            Assert.IsNotNull(widget.View);
            Assert.IsNotNull(widget.Context);
            Assert.AreEqual(1, tree.Widgets.Count);
            Assert.AreEqual(1, host.CreateCount);
        });

        [UnityTest]
        public System.Collections.IEnumerator 树销毁_子Widget逆序级联销毁_寿命令牌取消() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root");
            var journal = new List<string>();
            var first = await tree.CreateAsync(
                () => new ProbeWidget { Observer = entry => journal.Add("first:" + entry) },
                new UIWidgetLoadRequest("a", "Assets/A.prefab"));
            var second = await tree.CreateAsync(
                () => new ProbeWidget { Observer = entry => journal.Add("second:" + entry) },
                new UIWidgetLoadRequest("b", "Assets/B.prefab"));
            var firstView = (FakeWidgetView)first.View;
            var secondView = (FakeWidgetView)second.View;
            var token = tree.LifetimeToken;

            tree.Dispose();

            Assert.IsTrue(token.IsCancellationRequested, "树销毁必须取消寿命令牌。");
            Assert.IsTrue(tree.IsDisposed);
            Assert.AreEqual(1, first.DisposedCount);
            Assert.AreEqual(1, second.DisposedCount);
            Assert.IsTrue(firstView.IsDestroyed);
            Assert.IsTrue(secondView.IsDestroyed);
            CollectionAssert.AreEqual(new[] { "second:disposed", "first:disposed" },
                journal.FindAll(entry => entry.EndsWith(":disposed")), "级联销毁必须按逆序进行。");
            Assert.AreEqual(0, tree.Widgets.Count);
        });

        [UnityTest]
        public System.Collections.IEnumerator 树销毁后创建_抛ObjectDisposed且不调用宿主() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root");
            tree.Dispose();

            var thrown = false;
            try
            {
                await tree.CreateAsync<ProbeWidget>(new UIWidgetLoadRequest("slot", "Assets/Slot.prefab"));
            }
            catch (System.ObjectDisposedException)
            {
                thrown = true;
            }

            Assert.IsTrue(thrown, "销毁后的树必须拒绝创建。");
            Assert.AreEqual(0, host.CreateCount, "拒绝创建时不得触达宿主。");
        });

        [UnityTest]
        public System.Collections.IEnumerator 创建中树销毁_迟到视图被销毁且不回填() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var gate = new UniTaskCompletionSource<IUIWidgetView>();
            host.Handler = (request, ct) => gate.Task;
            var tree = new UIWidgetTree(host, "mount-root");

            var pending = tree.CreateAsync<ProbeWidget>(new UIWidgetLoadRequest("slot", "Assets/Slot.prefab"));
            await UniTask.Yield();
            tree.Dispose();

            var lateView = new FakeWidgetView("slot");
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

            Assert.IsTrue(canceled, "父树销毁后创建必须按取消收口。");
            Assert.IsTrue(lateView.IsDestroyed, "迟到视图必须被销毁，不得回填视图树。");
            Assert.AreEqual(0, tree.Widgets.Count);
        });

        [UnityTest]
        public System.Collections.IEnumerator 创建失败_异常上抛_同一树重试可成功() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var attempts = 0;
            host.Handler = (request, ct) =>
            {
                attempts++;
                if (attempts == 1)
                {
                    throw new UIException(EUIErrorCode.LoadFailed, "首次装载失败。");
                }

                return UniTask.FromResult<IUIWidgetView>(host.NewView(request));
            };

            var tree = new UIWidgetTree(host, "mount-root");
            var failed = false;
            try
            {
                await tree.CreateAsync<ProbeWidget>(new UIWidgetLoadRequest("slot", "Assets/Slot.prefab"));
            }
            catch (UIException)
            {
                failed = true;
            }

            Assert.IsTrue(failed);
            var widget = await tree.CreateAsync<ProbeWidget>(new UIWidgetLoadRequest("slot", "Assets/Slot.prefab"));
            Assert.AreEqual(1, widget.CreatedCount);
            Assert.AreEqual(1, tree.Widgets.Count);
            Assert.AreEqual(2, attempts);
        });

        [UnityTest]
        public System.Collections.IEnumerator 子Widget销毁_先释放自己的子树再销毁本视图() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root");
            var parent = await tree.CreateAsync<ProbeWidget>(new UIWidgetLoadRequest("parent", "Assets/P.prefab"));
            var parentView = (FakeWidgetView)parent.View;
            var child = await parent.Children.CreateAsync<ProbeWidget>(
                new UIWidgetLoadRequest("child", "Assets/C.prefab"));
            var childView = (FakeWidgetView)child.View;

            parent.Dispose();

            Assert.AreEqual(1, child.DisposedCount, "父 Widget 销毁必须级联子 Widget。");
            Assert.AreEqual(1, parent.DisposedCount);
            Assert.IsTrue(childView.IsDestroyed);
            Assert.IsTrue(parentView.IsDestroyed);
            Assert.IsFalse(parent.IsActive);
        });

        [UnityTest]
        public System.Collections.IEnumerator 激活停用_按状态去重_不重复回调() => UniTask.ToCoroutine(async () =>
        {
            var host = new FakeWidgetHost();
            var tree = new UIWidgetTree(host, "mount-root");
            var widget = await tree.CreateAsync<ProbeWidget>(new UIWidgetLoadRequest("slot", "Assets/Slot.prefab"));
            var view = (FakeWidgetView)widget.View;

            widget.Activate();
            widget.Activate();
            Assert.IsTrue(view.IsActive);

            widget.Deactivate();
            widget.Deactivate();

            Assert.AreEqual(1, widget.ActivatedCount);
            Assert.AreEqual(1, widget.DeactivatedCount);
            Assert.AreEqual(0, widget.DisposedCount);
            Assert.IsFalse(widget.IsActive);
            Assert.IsFalse(view.IsActive);
        });
    }
}
