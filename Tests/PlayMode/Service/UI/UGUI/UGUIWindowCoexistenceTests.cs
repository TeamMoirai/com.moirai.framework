using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.PlayMode.UGUI
{
    /// <summary>
    /// UGUI 独立 Host/视图共存测试：Host 自建 Canvas/Camera/Raycaster，不依赖门面 UI 根。
    /// </summary>
    /// <remarks>含 await 的用例统一经 <see cref="UniTask.ToCoroutine"/> 包装（迭代器内禁止 await）。</remarks>
    public sealed class UGUIWindowCoexistenceTests
    {
        [SetUp]
        public void SetUp()
        {
            _host = new UGUIHost(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), LoadProbeView);
        }

        [TearDown]
        public void TearDown()
        {
            _host?.Shutdown();
            _host = null;
        }

        private UGUIHost _host;

        /// <summary>
        /// CreateView_视图挂载到安全区根
        /// </summary>
        [UnityTest]
        public IEnumerator CreateView_MountsViewUnderSafeAreaRoot() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UGUIView)await _host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"), CancellationToken.None);
            await UniTask.Yield();

            Assert.IsNotNull(view);
            Assert.IsTrue(view.Root.transform.IsChildOf(_host.SafeAreaRoot));
        });

        /// <summary>
        /// View_SetInteractable_切换Raycaster与CanvasGroup
        /// </summary>
        [UnityTest]
        public IEnumerator View_SetInteractable_TogglesRaycasterAndCanvasGroup() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var view = (UGUIView)await _host.CreateView(new UIViewLoadRequest("probe", "ugui", "UI/probe"), CancellationToken.None);

            view.SetInteractable(false);
            Assert.IsFalse(view.ViewRaycaster.enabled);
            Assert.IsFalse(view.ViewCanvasGroup.interactable);

            view.SetInteractable(true);
            Assert.IsTrue(view.ViewRaycaster.enabled);
            Assert.IsTrue(view.ViewCanvasGroup.interactable);
        });

        private static UniTask<GameObject> LoadProbeView(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return UniTask.FromResult(new GameObject("ProbeView", typeof(RectTransform)));
        }
    }
}
