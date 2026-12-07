using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.UITK.Editor
{
    /// <summary>
    /// 一条收集结果：元素名、控件契约类型与元素类型名。
    /// </summary>
    public readonly struct UXMLBindData
    {
        /// <summary>元素名（映射字段名）。</summary>
        public readonly string ElementName;

        /// <summary>控件契约类型。</summary>
        public readonly Type ControlType;

        /// <summary>元素类型名。</summary>
        public readonly string ElementTypeName;

        /// <summary>
        /// 构造收集结果。
        /// </summary>
        /// <param name="elementName">元素名。</param>
        /// <param name="controlType">控件契约类型。</param>
        /// <param name="elementTypeName">元素类型名。</param>
        public UXMLBindData(string elementName, Type controlType, string elementTypeName)
        {
            ElementName = elementName;
            ControlType = controlType;
            ElementTypeName = elementTypeName;
        }
    }

    /// <summary>
    /// UXML 收集器：从 VisualTreeAsset 按 name 与元素类型映射控件契约。
    /// </summary>
    /// <remarks>
    /// 映射：Label → ITextView；Button → IButtonView；TextField → IInputView；ListView → IListView；
    /// Image（含 VisualElement 携背景图样）→ IImageView；无名/未知类型跳过。事件统一转主包输入契约，不暴露 UIElements 事件类型。
    /// </remarks>
    public sealed class UXMLCollector
    {
        /// <summary>
        /// 收集 UXML 资产中的可绑定元素。
        /// </summary>
        /// <param name="asset">UXML 资产。</param>
        /// <returns>收集结果列表。</returns>
        public List<UXMLBindData> Collect(VisualTreeAsset asset)
        {
            var results = new List<UXMLBindData>(32);
            if (asset == null)
            {
                return results;
            }

            var container = new VisualElement();
            asset.CloneTree(container);
            CollectElements(container, results);
            return results;
        }

        /// <summary>
        /// 递归收集元素。
        /// </summary>
        /// <param name="element">当前元素。</param>
        /// <param name="results">结果列表。</param>
        private static void CollectElements(VisualElement element, List<UXMLBindData> results)
        {
            var name = element.name;
            if (!string.IsNullOrEmpty(name))
            {
                TryMap(element, name, results);
            }

            for (var i = 0; i < element.childCount; i++)
            {
                CollectElements(element.ElementAt(i), results);
            }
        }

        /// <summary>
        /// 按元素类型映射契约；命中即产出。
        /// </summary>
        /// <param name="element">元素。</param>
        /// <param name="name">元素名。</param>
        /// <param name="results">结果列表。</param>
        /// <returns>命中为真。</returns>
        private static bool TryMap(VisualElement element, string name, List<UXMLBindData> results)
        {
            var elementType = element.GetType();

            if (element is Label)
            {
                results.Add(new UXMLBindData(name, typeof(global::Moirai.Atropos.UI.Controls.ITextView), elementType.Name));
                return true;
            }

            if (element is Button)
            {
                results.Add(new UXMLBindData(name, typeof(global::Moirai.Atropos.UI.Controls.IButtonView), elementType.Name));
                return true;
            }

            if (element is TextField)
            {
                results.Add(new UXMLBindData(name, typeof(global::Moirai.Atropos.UI.Controls.IInputView), elementType.Name));
                return true;
            }

            if (element is ListView)
            {
                results.Add(new UXMLBindData(name, typeof(global::Moirai.Atropos.UI.Controls.IListView), elementType.Name));
                return true;
            }

            if (element is Image || IsImageLike(element))
            {
                results.Add(new UXMLBindData(name, typeof(global::Moirai.Atropos.UI.Controls.IImageView), elementType.Name));
                return true;
            }

            return false;
        }

        /// <summary>
        /// 判断携带背景纹理的元素是否可作图片契约（运行时 UGUI Image 的 UITK 对位）。
        /// </summary>
        /// <param name="element">元素。</param>
        /// <returns>可映射为真。</returns>
        private static bool IsImageLike(VisualElement element)
        {
            var background = element.resolvedStyle.backgroundImage;
            return background.sprite != null || background.texture != null;
        }
    }
}
