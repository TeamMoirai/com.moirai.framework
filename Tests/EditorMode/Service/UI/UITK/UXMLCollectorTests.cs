using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Atropos.UI.Tests.EditorMode.UITK
{
    /// <summary>
    /// UXML 收集器测试：从 VisualTreeAsset 按 element.name 映射控件契约。
    /// </summary>
    public sealed class UXMLCollectorTests
    {
        [Test]
        public void Collect_NameLabel节点_生成ITextView映射()
        {
            var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Packages/com.moirai.framework/Tests/EditorMode/Service/UI/UITK/SampleData/HUD.uxml");
            Assume.That(asset, Is.Not.Null, "样例 UXML 缺失：Tests/EditorMode/Service/UI/UITK/SampleData/HUD.uxml");

            var data = new Moirai.Atropos.UI.UITK.Editor.UXMLCollector().Collect(asset);

            Assert.IsTrue(data.Any(x => x.ElementName == "NameLabel" && x.ControlType == typeof(ITextView)),
                "Label(name=NameLabel) 应映射 ITextView。");
        }

        [Test]
        public void Collect_各类元素_按类型映射契约()
        {
            var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Packages/com.moirai.framework/Tests/EditorMode/Service/UI/UITK/SampleData/HUD.uxml");
            Assume.That(asset, Is.Not.Null);

            var data = new Moirai.Atropos.UI.UITK.Editor.UXMLCollector().Collect(asset);

            Assert.IsTrue(data.Any(x => x.ElementName == "UseButton" && x.ControlType == typeof(IButtonView)),
                "Button(name=UseButton) 应映射 IButtonView。");
            Assert.IsTrue(data.Any(x => x.ElementName == "TitleInput" && x.ControlType == typeof(IInputView)),
                "TextField(name=TitleInput) 应映射 IInputView。");
            Assert.IsTrue(data.Any(x => x.ElementName == "ItemsList" && x.ControlType == typeof(IListView)),
                "ListView(name=ItemsList) 应映射 IListView。");
            Assert.IsTrue(data.Any(x => x.ElementName == "IconImage" && x.ControlType == typeof(IImageView)),
                "VisualElement(icon)/Image(name=IconImage) 应映射 IImageView。");
        }

        [Test]
        public void Collect_无名元素_跳过()
        {
            var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Packages/com.moirai.framework/Tests/EditorMode/Service/UI/UITK/SampleData/HUD.uxml");
            Assume.That(asset, Is.Not.Null);

            var data = new Moirai.Atropos.UI.UITK.Editor.UXMLCollector().Collect(asset);

            Assert.IsTrue(data.All(x => !string.IsNullOrEmpty(x.ElementName)), "无名元素不映射。");
        }

        [Test]
        public void Collect_未知元素类型_跳过()
        {
            var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Packages/com.moirai.framework/Tests/EditorMode/Service/UI/UITK/SampleData/HUD.uxml");
            Assume.That(asset, Is.Not.Null);

            var data = new Moirai.Atropos.UI.UITK.Editor.UXMLCollector().Collect(asset);

            Assert.IsFalse(data.Any(x => x.ElementName == "Spacer"), "未知元素类型不映射。");
        }
    }
}
