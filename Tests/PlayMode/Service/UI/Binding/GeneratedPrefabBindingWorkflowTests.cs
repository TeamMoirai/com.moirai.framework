using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Moirai.Atropos.UI.Tests.PlayMode.Binding
{
    public sealed class GeneratedPrefabBindingWorkflowTests
    {
        private const string PREFAB_RESOURCE = "BindingProbe";
        private const string WINDOW_ID = "bindingProbe";

        /// <summary>
        /// Prefab_生成Binder_属性命令绑定与退绑生效
        /// </summary>
        [UnityTest]
        public IEnumerator Prefab_GeneratedBinder_BindsPropertiesCommandsAndUnbinds() => UniTask.ToCoroutine(async () =>
        {
            var prefab = Resources.Load<GameObject>(PREFAB_RESOURCE);
            Assert.IsNotNull(prefab, "测试 Prefab 必须位于 Resources。");
            var instance = Object.Instantiate(prefab);
            try
            {
                var binder = instance.GetComponent<BindingProbeBinder>();
                Assert.IsNotNull(binder);
                var text = instance.transform.Find("Text@Name").GetComponent<Text>();
                var button = instance.transform.Find("Button@Submit").GetComponent<Button>();
                var viewModel = new BindingProbeViewModel();
                using var context = new BindingContext();

                binder.BindProperties(context, viewModel);
                binder.BindCommands(context, viewModel);
                Assert.AreEqual("hero", text.text);

                viewModel.Name.Value = "knight";
                Assert.AreEqual("knight", text.text);

                button.onClick.Invoke();
                Assert.AreEqual(1, viewModel.SubmitCount);

                binder.UnbindAll(context);
                viewModel.Name.Value = "parked";
                button.onClick.Invoke();
                Assert.AreEqual("knight", text.text, "退绑后源变化不得继续写视图。");
                Assert.AreEqual(1, viewModel.SubmitCount, "退绑后点击监听必须摘除。");
            }
            finally
            {
                Object.Destroy(instance);
                await UniTask.Yield();
            }
        });

        /// <summary>
        /// Window_真实Prefab_关闭停放与重开保持绑定
        /// </summary>
        [UnityTest]
        public IEnumerator Window_RealPrefab_ParkOnCloseAndRebindOnReopen() => UniTask.ToCoroutine(async () =>
        {
            UIWindowRegistry.ResetForTests();
            UIWindowRegistry.Register(typeof(BindingProbeWindow),
                new UIWindowDescriptor((int)EUILayer.UI, false, false, (byte)EUIModal.Inherit, -1f),
                () => new BindingProbeWindow());
            var service = new UIServiceBuilder()
                .WithBackend(new UGUIBackendFactory(new UGUIBackendDescriptor(EUIHostMode.OwnRoot), LoadProbePrefab))
                .Build();
            try
            {
                var first = await service.OpenAsync<BindingProbeWindow, UIEmptyArgs>(
                    WINDOW_ID, default, default, CancellationToken.None);
                Assert.IsTrue(first.IsSuccess);
                var window = (BindingProbeWindow)first.Window;
                var root = ((UGUIView)window.View).Root;
                var text = root.transform.Find("Text@Name").GetComponent<Text>();
                window.ViewModel.Name.Value = "opened";
                Assert.AreEqual("opened", text.text);

                await service.CloseAsync(first.WindowHandle, default, CancellationToken.None);
                Assert.AreEqual(EUIWindowState.Parked, window.Runtime.State);
                Assert.IsFalse(root.activeSelf);

                var second = await service.OpenAsync<BindingProbeWindow, UIEmptyArgs>(
                    WINDOW_ID, default, default, CancellationToken.None);
                Assert.IsTrue(second.IsSuccess);
                Assert.AreSame(window, second.Window);
                Assert.IsTrue(root.activeSelf);
                Assert.AreEqual("opened", text.text, "停放重开必须恢复当前 ViewModel 绑定值。");
            }
            finally
            {
                service.ShutdownForTests();
                UIWindowRegistry.ResetForTests();
            }
        });

        private static UniTask<GameObject> LoadProbePrefab(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var prefab = Resources.Load<GameObject>(PREFAB_RESOURCE);
            return UniTask.FromResult(Object.Instantiate(prefab));
        }
    }

    public sealed class BindingProbeWindow : UIWindow, IUIWindow<UIEmptyArgs>, IUIWindowBinding
    {
        public BindingProbeViewModel ViewModel { get; } = new BindingProbeViewModel();
        public BindingProbeBinder Binder { get; private set; }

        public void SetArgs(UIEmptyArgs args)
        {
        }

        protected override void OnViewReady(IUIView view)
        {
            Binder = (view as UGUIView)?.Root?.GetComponent<BindingProbeBinder>();
            if (Binder == null)
            {
                throw new UIException(EUIErrorCode.LoadFailed,
                    $"UIOPEN: 探针视图缺少 {nameof(BindingProbeBinder)}。");
            }
        }

        public void BindView(IUIView view, IBindingScope scope)
        {
            var context = (BindingContext)scope;
            Binder.BindProperties(context, ViewModel);
            Binder.BindCommands(context, ViewModel);
        }

        protected override void OnOpened()
        {
        }

        protected override void OnClosing()
        {
        }

        protected override void OnParked()
        {
        }

        protected override void OnDestroyed()
        {
            Binder = null;
        }

        protected override void OnOpenFailed()
        {
            Binder = null;
        }
    }
}
