using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UITK;
using Moirai.Atropos.Tests.EditorMode;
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

                var exception = await AsyncTestSupport.ThrowsAsync<UIException>(
                    () => host.CreateWidgetAsync(request, CancellationToken.None));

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
}
