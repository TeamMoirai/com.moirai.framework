using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;
using UnityEngine.TestTools;

namespace Moirai.Atropos.UI.Tests.EditorMode.UGUI
{
    public sealed class UGUIHostTests
    {
        /// <summary>
        /// 原名：CreateView_装载器返回视图_装配并返回同一实例
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator CreateView_LoaderReturnsView_AssemblesAndReturnsSameInstance() => UniTask.ToCoroutine(async () =>
        {
            var source = new GameObject("LoadedView", typeof(RectTransform));
            var request = default(UIViewLoadRequest);
            var host = new UGUIHost(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), (received, ct) =>
            {
                request = received;
                return UniTask.FromResult(source);
            });

            var view = await host.CreateView(new UIViewLoadRequest("window", "ugui", "view-asset", true),
                CancellationToken.None);

            Assert.AreSame(source, view.Root);
            Assert.AreEqual("window", request.WindowId);
            Assert.AreEqual("view-asset", request.AssetLocation);
            Assert.IsTrue(request.FromResources);
            Assert.IsNotNull(view.ViewCanvas);
            Assert.IsNotNull(view.ViewRaycaster);
            Assert.IsNotNull(view.ViewCanvasGroup);
            UnityEngine.Object.DestroyImmediate(source);
        });

        /// <summary>
        /// 原名：SetVisible_停放后恢复_根节点与Canvas同时激活
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator SetVisible_RestoreAfterPark_ActivatesRootAndCanvas() => UniTask.ToCoroutine(async () =>
        {
            var source = new GameObject("LoadedView", typeof(RectTransform));
            var host = new UGUIHost(new UGUIBackendDescriptor(EUIHostMode.OwnRoot),
                (received, ct) => UniTask.FromResult(source));
            try
            {
                var view = await host.CreateView(new UIViewLoadRequest("window", "ugui", "view-asset"),
                    CancellationToken.None);
                view.Park();
                Assert.IsFalse(view.Root.activeSelf);

                view.SetVisible(true);

                Assert.IsTrue(view.Root.activeSelf);
                Assert.IsTrue(view.ViewCanvas.enabled);
            }
            finally
            {
                host.Shutdown();
            }
        });

    }
}
