using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using FairyGUI;
using Moirai.Atropos.UI.Contracts;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Moirai.Plugin.FairyGUI.Tests.PlayMode
{
    /// <summary>
    /// FairyGUI 子视图宿主：模板装载、槽位挂载、移除与错误码。
    /// </summary>
    public sealed class FairyGUIWidgetHostTests
    {
        [UnityTest]
        public IEnumerator 创建Widget_挂到槽位_销毁后移出宿主() => UniTask.ToCoroutine(async () =>
        {
            var host = new FairyGUIHost(new FairyGUIBackendDescriptor(),
                (request, ct) => UniTask.FromResult<GObject>(new GComponent()));
            var mount = new GComponent();
            var request = new UIWidgetLoadRequest("probe", "Probe#probe", mount);

            var view = await host.CreateWidgetAsync(request, CancellationToken.None);

            Assert.IsInstanceOf<FairyGUIWidgetView>(view);
            var content = (GObject)view.Root;
            Assert.AreSame(mount, content.parent, "子视图应挂到请求槽位下。");
            Assert.AreEqual(1, host.GetWidgets().Count);

            host.DestroyWidget(view);

            Assert.IsNull(content.parent, "销毁后应从槽位移除。");
            Assert.AreEqual(0, host.GetWidgets().Count);
        });

        [UnityTest]
        public IEnumerator 缺少资产位置_抛InvalidRequest() => UniTask.ToCoroutine(async () =>
        {
            var host = new FairyGUIHost(new FairyGUIBackendDescriptor(),
                (request, ct) => UniTask.FromResult<GObject>(new GComponent()));

            try
            {
                await host.CreateWidgetAsync(new UIWidgetLoadRequest("probe", string.Empty, new GComponent()),
                    CancellationToken.None);
                Assert.Fail("期望抛出 UIException。");
            }
            catch (Moirai.Atropos.UI.Contracts.UIException exception)
            {
                Assert.AreEqual(Moirai.Atropos.UI.Contracts.EUIErrorCode.InvalidRequest, exception.ErrorCode);
            }
        });
    }
}
