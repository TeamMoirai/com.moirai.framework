using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Controls;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Moirai.Atropos.UI.UGUI.Binding;

namespace Moirai.Atropos.UI.Tests.PlayMode.Binding
{
    /// <summary>
    /// UGUI 绑定工作流验证：节点收集 → 适配器创建 → 控件契约写入。
    /// </summary>
    public sealed class UGUIBindingWorkflowTests
    {
        /// <summary>
        /// Collect_创建适配器_契约写入落到UGUI组件
        /// </summary>
        [UnityTest]
        public IEnumerator Collect_CreatesAdapter_ContractWriteLandsOnUGUIComponent() => UniTask.ToCoroutine(async () =>
        {
            var root = new GameObject("WorkflowRoot");
            var textObject = new GameObject("Text@Name", typeof(Text));
            textObject.transform.SetParent(root.transform);
            var text = textObject.GetComponent<Text>();
            text.text = "init";

            var collector = new Moirai.Atropos.UI.UGUI.Binding.UIBindDataCollector();
            var data = collector.Collect(root);
            Assert.IsNotEmpty(data, "收集应命中 Text@Name。");

            var factory = new UGUIControlAdapterFactory();
            Assert.IsTrue(factory.TryCreate(text, out var adapter), "Text 组件应创建适配器。");
            var textView = ((IUIControlAdapter<ITextView>)adapter).Control;
            textView.SetText("bound");

            Assert.AreEqual("bound", text.text, "契约写入应落地 UGUI 组件。");

            Object.Destroy(root);
            await UniTask.Yield();
        });

        /// <summary>
        /// ButtonAdapter_点击回调_触发命令写入
        /// </summary>
        [UnityTest]
        public IEnumerator ButtonAdapter_ClickCallback_TriggersCommandWrite() => UniTask.ToCoroutine(async () =>
        {
            var root = new GameObject("WorkflowRoot");
            var buttonObject = new GameObject("Button@Submit", typeof(Button));
            buttonObject.transform.SetParent(root.transform);
            var button = buttonObject.GetComponent<Button>();

            var factory = new UGUIControlAdapterFactory();
            Assert.IsTrue(factory.TryCreate(button, out var adapter));
            var buttonView = ((IUIControlAdapter<IButtonView>)adapter).Control;
            int clicks = 0;
            buttonView.AddClickListener(() => clicks++);
            button.onClick.Invoke();

            Assert.AreEqual(1, clicks, "契约点击监听应转发 UGUI 点击。");

            buttonView.IsInteractable = false;
            Assert.IsFalse(button.interactable, "契约交互态应落地组件。");

            Object.Destroy(root);
            await UniTask.Yield();
        });
    }
}
