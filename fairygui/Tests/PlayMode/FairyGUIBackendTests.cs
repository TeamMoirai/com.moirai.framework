using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using FairyGUI;
using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.FairyGUI.Controls;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;
using UnityEngine.TestTools;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.FairyGUI.Tests.PlayMode
{
    /// <summary>
    /// FairyGUI 后端：全局 Stage 宿主、示例包装载、深度排序与控件适配。
    /// </summary>
    public sealed class FairyGUIBackendTests
    {
        [TearDown]
        public void TearDown()
        {
            if (UIPackage.GetByName("Basics") != null)
            {
                UIPackage.RemovePackage("Basics");
            }
        }

        [UnityTest]
        public IEnumerator 后端_初始化_Stage挂到场景UI根() => UniTask.ToCoroutine(async () =>
        {
            var sceneRoot = Moirai.Atropos.UI.UIAccess.UIRoot;
            GameObject created = null;
            if (sceneRoot == null)
            {
                created = new GameObject("UIRoot", typeof(UGUIRootBinding));
                sceneRoot = created.transform;
            }

            var stageWorldBefore = Stage.inst.gameObject.transform.position;
            var backend = new FairyGUIBackend(new FairyGUIBackendDescriptor());
            try
            {
                Assert.AreEqual(EUIErrorCode.None, backend.Initialize());
                Assert.IsNotNull(backend.Host);
                Assert.AreSame(GRoot.inst, backend.Host.Root);
                Assert.AreSame(Stage.inst, backend.Host.Stage);
                Assert.AreSame(sceneRoot, Stage.inst.gameObject.transform.parent);
                Assert.AreEqual(stageWorldBefore, Stage.inst.gameObject.transform.position,
                    "挂到场景 UI 根不得改变 Stage 世界变换，否则 FairyGUI 内容会偏离相机。");
                await UniTask.Yield();
            }
            finally
            {
                backend.Shutdown();
                Assert.IsNull(Stage.inst.gameObject.transform.parent,
                    "关停只摘除 Stage，Stage 归 FairyGUI 全局单例所有。");
                if (created != null)
                {
                    UObject.DestroyImmediate(created);
                }
            }
        });

        [UnityTest]
        public IEnumerator 后端_装载示例包_创建可见视图() => UniTask.ToCoroutine(async () =>
        {
            Assume.That(Resources.Load<TextAsset>("UI/Basics_fui"), Is.Not.Null,
                "缺少 FairyGUI 示例包 UI/Basics。");
            var backend = new FairyGUIBackend(new FairyGUIBackendDescriptor());
            try
            {
                Assert.AreEqual(EUIErrorCode.None, backend.Initialize());
                var view = (FairyGUIView)await backend.LoadViewAsync(
                    new UIViewLoadRequest("Main", "fairygui", "UI/Basics#Main"), CancellationToken.None);

                Assert.IsNotNull(view.Content);
                Assert.IsTrue(view.Content.visible);
                Assert.IsNotNull(view.Content.parent);

                view.SetVisible(false);
                Assert.IsFalse(view.Content.visible);
                view.SetVisible(true);
                Assert.IsTrue(view.Content.visible);

                view.SetInteractable(false);
                Assert.IsFalse(view.Content.touchable);

                view.Destroy();
                Assert.IsNull(view.Content.parent);
                await UniTask.Yield();
            }
            finally
            {
                backend.Shutdown();
            }
        });

        [UnityTest]
        public IEnumerator 后端_资产路径与小写标识_归一装载() => UniTask.ToCoroutine(async () =>
        {
            Assume.That(Resources.Load<TextAsset>("UI/Basics_fui"), Is.Not.Null,
                "缺少 FairyGUI 示例包 UI/Basics。");
            var backend = new FairyGUIBackend(new FairyGUIBackendDescriptor());
            try
            {
                Assert.AreEqual(EUIErrorCode.None, backend.Initialize());
                var view = (FairyGUIView)await backend.LoadViewAsync(
                    new UIViewLoadRequest("windowa", "fairygui",
                        "Assets/FairyGUIExamples/Resources/UI/Basics_fui.bytes"),
                    CancellationToken.None);

                Assert.IsNotNull(view.Content);
                Assert.IsTrue(view.Content.visible);
                view.Destroy();
                await UniTask.Yield();
            }
            finally
            {
                backend.Shutdown();
            }
        });

        [UnityTest]
        public IEnumerator 视图_深度_按逻辑排序() => UniTask.ToCoroutine(async () =>
        {
            var serial = 0;
            var backend = new FairyGUIBackend(new FairyGUIBackendDescriptor(),
                (request, ct) =>
                {
                    ct.ThrowIfCancellationRequested();
                    var content = new GComponent { name = $"{request.WindowId}_{serial++}" };
                    return UniTask.FromResult<GObject>(content);
                });
            try
            {
                Assert.AreEqual(EUIErrorCode.None, backend.Initialize());
                var first = (FairyGUIView)await backend.LoadViewAsync(
                    new UIViewLoadRequest("first", "fairygui", "probe"), CancellationToken.None);
                var second = (FairyGUIView)await backend.LoadViewAsync(
                    new UIViewLoadRequest("second", "fairygui", "probe"), CancellationToken.None);
                var root = backend.Host.Root;

                first.SetDepth(20);
                second.SetDepth(10);
                Assert.Less(root.GetChildIndex(second.Content), root.GetChildIndex(first.Content));
                Assert.AreEqual(20, first.Content.sortingOrder);
                Assert.AreEqual(10, second.Content.sortingOrder);

                first.SetDepth(5);
                Assert.Less(root.GetChildIndex(first.Content), root.GetChildIndex(second.Content));
                await UniTask.Yield();
            }
            finally
            {
                backend.Shutdown();
            }
        });

        [UnityTest]
        public IEnumerator 控件适配_文本按钮输入() => UniTask.ToCoroutine(async () =>
        {
            var text = new GTextField();
            var textView = new FairyGUITextView(text);
            textView.SetText("hello");
            Assert.AreEqual("hello", text.text);

            var button = new GButton();
            var buttonView = new FairyGUIButtonView(button);
            var clicks = 0;
            buttonView.AddClickListener(() => clicks++);
            button.onClick.Call();
            Assert.AreEqual(1, clicks);
            buttonView.IsInteractable = false;
            Assert.IsFalse(button.touchable);

            var input = new GTextInput();
            var inputView = new FairyGUIInputView(input);
            string changed = null;
            inputView.AddValueChangedListener(value => changed = value);
            inputView.Value = "typed";
            Assert.AreEqual("typed", input.text);
            input.onChanged.Call();
            Assert.AreEqual("typed", changed);

            await UniTask.Yield();
        });
    }
}
