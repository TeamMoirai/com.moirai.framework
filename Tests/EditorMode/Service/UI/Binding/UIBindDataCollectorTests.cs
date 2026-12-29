using System.Linq;
using NUnit.Framework;
using Moirai.Atropos.UI.Controls;
using Moirai.Atropos.UI.UGUI;
using UnityEngine;
using UnityEngine.UI;
using Moirai.Atropos.UI.UGUI.Controls;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    /// <summary>
    /// 节点收集器测试：Text@Name 等节点命名约定 → 契约字段映射。
    /// </summary>
    public sealed class UIBindDataCollectorTests
    {
        /// <summary>
        /// 原名：Collect_Text_Name节点_生成NameLabel字段
        /// </summary>
        [Test]
        public void Collect_TextAtName_GeneratesNameLabelField()
        {
            var root = new GameObject("Root");
            var text = new GameObject("Text@Name").AddComponent<Text>();
            text.transform.SetParent(root.transform);

            var data = new Moirai.Atropos.UI.UGUI.Binding.UIBindDataCollector().Collect(root);

            Assert.IsTrue(data.Any(x => x.FieldName == "NameLabel" && x.ControlType == typeof(ITextView)),
                "Text@Name 应映射为 NameLabel 字段与 ITextView 契约。");
            Assert.AreSame(text, data.Single(x => x.FieldName == "NameLabel").SourceComponent);
            Assert.AreEqual(typeof(Text), data.Single(x => x.FieldName == "NameLabel").SerializedType);
        }

        /// <summary>
        /// 原名：Collect_各类控件_按约定后缀映射
        /// </summary>
        [Test]
        public void Collect_ControlSuffixes_MapToContractViews()
        {
            var root = new GameObject("Root");
            MakeChild<Image>(root, "Image@Icon");
            MakeChild<Button>(root, "Button@Submit");
            MakeChild<InputField>(root, "Input@Title");
            MakeChild<UGUIListView>(root, "List@Items");

            var data = new Moirai.Atropos.UI.UGUI.Binding.UIBindDataCollector().Collect(root);

            Assert.IsTrue(data.Any(x => x.FieldName == "IconImage" && x.ControlType == typeof(IImageView)));
            Assert.IsTrue(data.Any(x => x.FieldName == "SubmitButton" && x.ControlType == typeof(IButtonView)));
            Assert.IsTrue(data.Any(x => x.FieldName == "TitleInput" && x.ControlType == typeof(IInputView)));
            Assert.IsTrue(data.Any(x => x.FieldName == "ItemsList" && x.ControlType == typeof(IListView)));
        }

        /// <summary>
        /// 原名：Collect_Widget组件_生成可回绑字段
        /// </summary>
        [Test]
        public void Collect_WidgetComponent_GeneratesRebindableField()
        {
            var root = new GameObject("Root");
            var widget = new GameObject("ProbeWidget@Slot");
            widget.AddComponent<ProbeWidget>();
            widget.transform.SetParent(root.transform);
            MakeChild<Text>(widget, "Text@Inner");

            var data = new Moirai.Atropos.UI.UGUI.Binding.UIBindDataCollector().Collect(root);
            var entry = data.Single(x => x.FieldName == "SlotWidget");

            Assert.IsTrue(entry.IsWidget);
            Assert.AreEqual(typeof(ProbeWidget), entry.SerializedType);
            Assert.AreSame(widget.GetComponent<ProbeWidget>(), entry.SourceComponent);
            Assert.IsTrue(data.All(x => x.FieldName != "InnerLabel"));
        }

        /// <summary>
        /// 原名：Collect_数组节点_合并为按序号排列的序列化字段
        /// </summary>
        [Test]
        public void Collect_ArrayNodes_CombinedIntoOrderedSerializedField()
        {
            var root = new GameObject("Root");
            var first = MakeChild<Button>(root, "ButtonCom@Tab0");
            var second = MakeChild<Button>(root, "ButtonCom@Tab1");

            var data = new Moirai.Atropos.UI.UGUI.Binding.UIBindDataCollector().Collect(root);
            var entry = data.Single(x => x.FieldName == "TabButtons");

            Assert.IsTrue(entry.IsArray);
            Assert.AreEqual(typeof(Button[]), entry.SerializedType);
            Assert.AreEqual(2, entry.Sources.Length);
            Assert.AreSame(first.GetComponent<Button>(), entry.Sources[0]);
            Assert.AreSame(second.GetComponent<Button>(), entry.Sources[1]);
        }

        /// <summary>
        /// 构造带组件的子节点。
        /// </summary>
        /// <param name="parent">父节点。</param>
        /// <param name="name">节点名。</param>
        /// <returns>子节点。</returns>
        private static GameObject MakeChild<TComponent>(GameObject parent, string name)
            where TComponent : Component
        {
            var child = new GameObject(name, typeof(TComponent));
            child.transform.SetParent(parent.transform);
            return child;
        }
    }

    public sealed class ProbeWidget : UIBindComponent
    {
    }
}
