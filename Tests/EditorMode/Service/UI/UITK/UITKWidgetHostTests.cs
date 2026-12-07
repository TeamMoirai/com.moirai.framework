using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UITK;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.Tests.EditorMode.UITK
{
    /// <summary>
    /// UITK 子视图宿主：模板装载、槽位挂载、移除与错误码。
    /// </summary>
    public sealed class UITKWidgetHostTests
    {
        [UnityTest]
        public System.Collections.IEnumerator 创建Widget_挂到槽位_销毁后移出宿主() =>
            UniTask.ToCoroutine(async () =>
            {
                var host = CreateHost();
                var mount = new VisualElement();
                var request = new UIWidgetLoadRequest("probe", "Assets/Probe.uxml", mount);

                var view = await host.CreateWidgetAsync(request, CancellationToken.None);

                var root = (VisualElement)view.Root;
                Assert.AreEqual("probe", root.name);
                Assert.AreSame(mount, root.parent, "子视图应挂到请求槽位下。");
                Assert.AreEqual(1, host.GetWidgets().Count);

                host.DestroyWidget(view);

                Assert.IsNull(root.parent, "销毁后应从槽位移除。");
                Assert.AreEqual(0, host.GetWidgets().Count);
            });

        [UnityTest]
        public System.Collections.IEnumerator 切换显隐_改写显示样式() =>
            UniTask.ToCoroutine(async () =>
            {
                var host = CreateHost();
                var view = await host.CreateWidgetAsync(
                    new UIWidgetLoadRequest("probe", "Assets/Probe.uxml", new VisualElement()),
                    CancellationToken.None);

                view.SetActive(false);
                Assert.AreEqual(DisplayStyle.None, ((VisualElement)view.Root).style.display.value);

                view.SetActive(true);
                Assert.AreEqual(DisplayStyle.Flex, ((VisualElement)view.Root).style.display.value);
            });

        [UnityTest]
        public System.Collections.IEnumerator 缺少槽位_抛InvalidRequest() =>
            UniTask.ToCoroutine(async () =>
            {
                var host = CreateHost();
                var request = new UIWidgetLoadRequest("probe", "Assets/Probe.uxml");

                var exception = await AsyncAssert.ThrowsAsync<UIException>(
                    async () => await host.CreateWidgetAsync(request, CancellationToken.None));

                Assert.AreEqual(EUIErrorCode.InvalidRequest, exception.ErrorCode);
            });

        private static UITKHost CreateHost()
        {
            return new UITKHost(
                new UITKBackendDescriptor(),
                (request, ct) => UniTask.FromResult(new VisualElement()),
                null);
        }
    }

    /// <summary>
    /// UniTask 版异步断言助手。
    /// </summary>
    internal static class AsyncAssert
    {
        /// <summary>
        /// 断言异步委托抛出指定异常并返回该异常。
        /// </summary>
        /// <typeparam name="TException">期望异常类型。</typeparam>
        /// <param name="action">待执行委托。</param>
        /// <returns>捕获到的异常。</returns>
        public static async UniTask<TException> ThrowsAsync<TException>(Func<UniTask> action)
            where TException : Exception
        {
            try
            {
                await action();
            }
            catch (TException exception)
            {
                return exception;
            }

            Assert.Fail("期望抛出 " + typeof(TException).Name + "，但未抛出。");
            return null;
        }
    }
}
