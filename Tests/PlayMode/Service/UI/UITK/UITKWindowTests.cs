using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using System.Threading;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.UITK;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.Tests.PlayMode.UITK
{
    /// <summary>
    /// UITK 独立 Host/窗口测试：Host 自建 UIDocument + PanelSettings，宿主根挂到 UI 根下统一编组。
    /// </summary>
    public sealed class UITKWindowTests
    {
        [SetUp]
        public void SetUp()
        {
            UIRootBinding.Internal_ResetForTests();
            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _host = new UITKHost(new UITKBackendDescriptor(), LoadProbeView, _panelSettings);
        }

        [TearDown]
        public void TearDown()
        {
            _host?.Shutdown();
            _host = null;
            if (_panelSettings != null)
            {
                UObject.Destroy(_panelSettings);
                _panelSettings = null;
            }

            var registered = UIRootBinding.TryResolve();
            if (registered != null)
            {
                UObject.Destroy(registered.gameObject);
            }

            UIRootBinding.Internal_ResetForTests();
        }

        private UITKHost _host;
        private PanelSettings _panelSettings;

        /// <summary>
        /// Initialize_创建独立UIDocument宿主
        /// </summary>
        [UnityTest]
        public IEnumerator Initialize_CreatesIndependentUIDocumentHost()
        {
            var result = _host.Initialize();

            Assert.AreEqual(EUIErrorCode.None, result.ErrorCode);
            Assert.IsNotNull(_host.PanelSettings);
            Assert.IsNotNull(_host.Root);
            yield break;
        }

        /// <summary>
        /// CreateView_资产缺失_抛结构化失败
        /// </summary>
        [UnityTest]
        public IEnumerator CreateView_MissingAsset_ThrowsStructuredFailure() => UniTask.ToCoroutine(async () =>
        {
            var host = new UITKHost(new UITKBackendDescriptor(),
                static (request, ct) => UniTask.FromResult<VisualElement>(null), _panelSettings);
            try
            {
                host.Initialize();
                try
                {
                    await host.CreateView(new UIViewLoadRequest("missing", "uitk", "UIT/missing"),
                        CancellationToken.None);
                    Assert.Fail("资产缺失必须拒绝创建视图。");
                }
                catch (UIException exception)
                {
                    Assert.AreEqual(EUIErrorCode.ViewAssetMissing, exception.ErrorCode);
                }
            }
            finally
            {
                host.Shutdown();
            }
        });

        /// <summary>
        /// CreateView_已取消_不创建文档壳
        /// </summary>
        [UnityTest]
        public IEnumerator CreateView_Cancelled_DoesNotCreateDocumentShell() => UniTask.ToCoroutine(async () =>
        {
            _host.Initialize();
            var childCount = _host.Root.transform.childCount;
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            try
            {
                await _host.CreateView(new UIViewLoadRequest("cancelled", "uitk", "UIT/cancelled"),
                    cancellation.Token);
                Assert.Fail("已取消请求不得创建视图。");
            }
            catch (OperationCanceledException)
            {
            }

            Assert.AreEqual(childCount, _host.Root.transform.childCount);
        });

        private static UniTask<VisualElement> LoadProbeView(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return UniTask.FromResult(new VisualElement { name = request.WindowId + "_Content" });
        }
    }
}
