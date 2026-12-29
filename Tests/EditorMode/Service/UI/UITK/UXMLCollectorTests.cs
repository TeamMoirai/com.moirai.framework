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
        /// <summary>
        /// 原名：Collect_各类元素_按类型映射契约
        /// </summary>
        [Test]
        public void Collect_ElementKinds_MapsControlContracts()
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

    }
}
