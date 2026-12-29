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
        /// <summary>
        /// 原名：创建Widget_挂到槽位_销毁后移出宿主
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator CreateWidget_MountsToSlot_RemovesFromHostOnDestroy() =>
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

        /// <summary>
        /// 原名：缺少槽位_抛InvalidRequest
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator MissingSlot_ThrowsInvalidRequest() =>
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
