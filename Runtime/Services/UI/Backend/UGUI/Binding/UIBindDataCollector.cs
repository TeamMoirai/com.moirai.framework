using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Moirai.Atropos.UI.Controls;
using UnityEngine.UI;
using Moirai.Atropos.UI.UGUI.Controls;

namespace Moirai.Atropos.UI.UGUI.Binding
{
    /// <summary>
    /// 一条收集结果：字段名、控件契约类型、具体序列化类型与来源组件。
    /// </summary>
    public readonly struct UIBindData
    {
        /// <summary>生成的字段名。</summary>
        public readonly string FieldName;

        /// <summary>控件契约类型。</summary>
        public readonly Type ControlType;

        /// <summary>Prefab 序列化字段类型。</summary>
        public readonly Type SerializedType;

        /// <summary>来源组件；数组按节点序号排列。GameObject 绑定为空。</summary>
        public readonly Component[] Sources;

        /// <summary>来源对象（组件或 GameObject）；数组按节点序号排列。</summary>
        public readonly UnityEngine.Object[] SourceObjects;

        /// <summary>推导出的 ViewModel 成员名。</summary>
        public readonly string MemberName;

        /// <summary>是否为数组字段。</summary>
        public readonly bool IsArray;

        /// <summary>是否为 Widget 引用字段。</summary>
        public readonly bool IsWidget;

        /// <summary>
        /// 构造单控件收集结果。
        /// </summary>
        /// <param name="fieldName">生成的字段名。</param>
        /// <param name="controlType">控件契约类型。</param>
        /// <param name="sourceComponent">来源组件。</param>
        /// <param name="isArray">是否为数组字段。</param>
        public UIBindData(string fieldName, Type controlType, Component sourceComponent, bool isArray)
            : this(fieldName, controlType, sourceComponent?.GetType(),
                sourceComponent != null ? new[] { sourceComponent } : Array.Empty<Component>(),
                isArray, false, DeriveMemberName(fieldName))
        {
        }

        /// <summary>
        /// 构造完整收集结果。
        /// </summary>
        /// <param name="fieldName">生成的字段名。</param>
        /// <param name="controlType">控件契约类型。</param>
        /// <param name="serializedType">Prefab 序列化字段类型。</param>
        /// <param name="sources">来源组件。</param>
        /// <param name="isArray">是否为数组字段。</param>
        /// <param name="isWidget">是否为 Widget 引用字段。</param>
        /// <param name="memberName">推导出的 ViewModel 成员名。</param>
        public UIBindData(string fieldName, Type controlType, Type serializedType,
            Component[] sources, bool isArray, bool isWidget, string memberName)
        {
            FieldName = fieldName;
            ControlType = controlType;
            SerializedType = serializedType;
            Sources = sources ?? Array.Empty<Component>();
            SourceObjects = Sources;
            MemberName = memberName;
            IsArray = isArray;
            IsWidget = isWidget;
        }

        /// <summary>
        /// 构造对象来源的收集结果（GameObject 等非组件引用）。
        /// </summary>
        /// <param name="fieldName">生成的字段名。</param>
        /// <param name="controlType">控件契约类型；无契约为空。</param>
        /// <param name="serializedType">Prefab 序列化字段类型。</param>
        /// <param name="sources">来源对象。</param>
        /// <param name="isArray">是否为数组字段。</param>
        /// <param name="isWidget">是否为 Widget 引用字段。</param>
        /// <param name="memberName">推导出的 ViewModel 成员名。</param>
        public UIBindData(string fieldName, Type controlType, Type serializedType,
            UnityEngine.Object[] sources, bool isArray, bool isWidget, string memberName)
        {
            FieldName = fieldName;
            ControlType = controlType;
            SerializedType = serializedType;
            Sources = Array.Empty<Component>();
            SourceObjects = sources ?? Array.Empty<UnityEngine.Object>();
            MemberName = memberName;
            IsArray = isArray;
            IsWidget = isWidget;
        }

        /// <summary>获取首个来源组件；数组为空时返回 <c>null</c>。</summary>
        public Component SourceComponent => Sources != null && Sources.Length > 0 ? Sources[0] : null;

        /// <summary>获取首个来源对象（组件或 GameObject）；数组为空时返回 <c>null</c>。</summary>
        public UnityEngine.Object SourceObject =>
            SourceObjects != null && SourceObjects.Length > 0 ? SourceObjects[0] : null;

        /// <summary>
        /// 从字段名推导 ViewModel 成员名。
        /// </summary>
        /// <param name="fieldName">字段名。</param>
        /// <returns>成员名。</returns>
        private static string DeriveMemberName(string fieldName)
        {
            string[] suffixes =
            {
                "Labels", "Images", "Buttons", "Inputs", "Lists", "Widgets",
                "Label", "Image", "Button", "Input", "List", "Widget"
            };
            foreach (var suffix in suffixes)
            {
                if (fieldName.EndsWith(suffix, StringComparison.Ordinal)
                    && fieldName.Length > suffix.Length)
                {
                    return fieldName.Substring(0, fieldName.Length - suffix.Length);
                }
            }

            return fieldName;
        }
    }

    /// <summary>
    /// 节点收集器：按节点命名约定把层级映射成绑定字段。
    /// </summary>
    /// <remarks>
    /// 约定（对齐旧生成工作流）： <c>Text@Name</c> → <c>NameLabel</c>；<c>Image@Icon</c> → <c>IconImage</c>；
    /// <c>Button@Submit</c> → <c>SubmitButton</c>；<c>Input@Title</c> → <c>TitleInput</c>；<c>List@Items</c> → <c>ItemsList</c>；
    /// <c>ButtonCom@Tab0</c> → 数组字段 <c>TabButtons</c>；<c>WidgetClass@Tag</c> → Widget 根节点停止递归。
    /// </remarks>
    public sealed class UIBindDataCollector
    {
        /// <summary>
        /// 收集根节点下的全部绑定字段。
        /// </summary>
        /// <param name="root">根节点。</param>
        /// <returns>收集结果列表。</returns>
        public List<UIBindData> Collect(GameObject root)
        {
            var results = new List<UIBindData>(32);
            if (root == null)
            {
                return results;
            }

            CollectTransform(root.transform, results);
            return results;
        }

        /// <summary>
        /// 递归收集节点。
        /// </summary>
        /// <param name="transform">当前节点。</param>
        /// <param name="results">收集结果列表。</param>
        private void CollectTransform(Transform transform, List<UIBindData> results)
        {
            if (TryCollectWidget(transform, results) || TryCollectSingle(transform, results))
            {
                return;
            }

            CollectArrayGroups(transform, results);
            for (var i = 0; i < transform.childCount; i++)
            {
                var child = transform.GetChild(i);
                if (IsArrayNode(child.name))
                {
                    continue;
                }

                CollectTransform(child, results);
            }
        }

        /// <summary>
        /// 收集 Widget 根引用并停止递归。
        /// </summary>
        /// <param name="transform">当前节点。</param>
        /// <param name="results">收集结果列表。</param>
        /// <returns>命中 Widget 节点为真。</returns>
        private static bool TryCollectWidget(Transform transform, List<UIBindData> results)
        {
            if (!TryParseNodeName(transform.name, out var kind, out var localName)
                || (kind != "Widget" && !kind.EndsWith("Widget", StringComparison.Ordinal)))
            {
                return false;
            }

            var widget = transform.GetComponent<UIBindComponent>();
            if (widget != null)
            {
                var fieldName = SanitizeIdentifier(localName + "Widget");
                results.Add(new UIBindData(fieldName, widget.GetType(), widget.GetType(),
                    new Component[] { widget }, false, true, SanitizeIdentifier(localName)));
            }

            return true;
        }

        /// <summary>
        /// 收集单控件字段并停止递归。
        /// </summary>
        /// <param name="transform">当前节点。</param>
        /// <param name="results">收集结果列表。</param>
        /// <returns>命中控件节点为真。</returns>
        private static bool TryCollectSingle(Transform transform, List<UIBindData> results)
        {
            if (!TryParseNodeName(transform.name, out var kind, out var localName)
                || !IsKnownKind(kind))
            {
                return false;
            }

            if (TryResolveControl(kind, transform.gameObject, out var component, out var contract,
                    out var suffix))
            {
                results.Add(new UIBindData(SanitizeIdentifier(localName + suffix), contract, component, false));
            }

            return true;
        }

        /// <summary>
        /// 解析控件节点名。
        /// </summary>
        /// <param name="nodeName">节点名。</param>
        /// <param name="kind">控件 Kind。</param>
        /// <param name="localName">本地名。</param>
        /// <returns>解析成功为真。</returns>
        private static bool TryParseNodeName(string nodeName, out string kind, out string localName)
        {
            kind = null;
            localName = null;
            var atIndex = nodeName.IndexOf('@');
            if (atIndex <= 0 || atIndex >= nodeName.Length - 1)
            {
                return false;
            }

            kind = nodeName.Substring(0, atIndex);
            localName = nodeName.Substring(atIndex + 1);
            return true;
        }

        /// <summary>
        /// 清洗为合法 C# 标识符。
        /// </summary>
        /// <param name="raw">原始名称。</param>
        /// <returns>合法标识符。</returns>
        private static string SanitizeIdentifier(string raw)
        {
            var builder = new StringBuilder(raw.Length);
            foreach (var character in raw)
            {
                builder.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');
            }

            var sanitized = builder.ToString();
            if (sanitized.Length == 0 || char.IsDigit(sanitized[0]))
            {
                sanitized = "_" + sanitized;
            }

            return sanitized;
        }

        /// <summary>
        /// 判断 Kind 是否为已知控件。
        /// </summary>
        /// <param name="kind">控件 Kind。</param>
        /// <returns>已知控件为真。</returns>
        private static bool IsKnownKind(string kind)
        {
            return kind == "Text" || kind == "Image" || kind == "Button"
                   || kind == "Input" || kind == "List";
        }

        /// <summary>
        /// 收集当前层级的数组节点组。
        /// </summary>
        /// <param name="parent">父节点。</param>
        /// <param name="results">收集结果列表。</param>
        private static void CollectArrayGroups(Transform parent, List<UIBindData> results)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (!TryParseArrayNode(child.name, out var kind, out var localName, out _))
                {
                    continue;
                }

                var groupKey = kind + "::" + localName;
                if (!seen.Add(groupKey))
                {
                    continue;
                }

                var nodes = new List<(int Index, GameObject Node)>();
                for (var j = 0; j < parent.childCount; j++)
                {
                    var candidate = parent.GetChild(j);
                    if (TryParseArrayNode(candidate.name, out var candidateKind,
                            out var candidateName, out var candidateIndex)
                        && candidateKind == kind && candidateName == localName)
                    {
                        nodes.Add((candidateIndex, candidate.gameObject));
                    }
                }

                nodes.Sort((left, right) => left.Index.CompareTo(right.Index));
                if (!TryResolveControl(kind, nodes[0].Node, out var component, out var contract,
                        out var suffix))
                {
                    continue;
                }

                var componentType = component.GetType();
                var sources = new Component[nodes.Count];
                for (var n = 0; n < nodes.Count; n++)
                {
                    if (!TryResolveControl(kind, nodes[n].Node, out component, out _, out _))
                    {
                        sources[n] = null;
                        continue;
                    }

                    sources[n] = component;
                }

                results.Add(new UIBindData(SanitizeIdentifier(localName + Pluralize(suffix)), contract,
                    componentType.MakeArrayType(), sources, true, false, SanitizeIdentifier(localName)));
            }
        }

        /// <summary>
        /// 解析数组节点名。
        /// </summary>
        /// <param name="nodeName">节点名。</param>
        /// <param name="kind">控件 Kind。</param>
        /// <param name="localName">数组基名。</param>
        /// <param name="index">数组序号。</param>
        /// <returns>解析成功为真。</returns>
        private static bool TryParseArrayNode(string nodeName, out string kind,
            out string localName, out int index)
        {
            kind = null;
            localName = null;
            index = -1;
            var atIndex = nodeName.IndexOf('@');
            if (atIndex <= 0 || atIndex >= nodeName.Length - 1)
            {
                return false;
            }

            kind = nodeName.Substring(0, atIndex);
            if (!kind.EndsWith("Com", StringComparison.Ordinal))
            {
                return false;
            }

            kind = kind.Substring(0, kind.Length - 3);
            var rawName = nodeName.Substring(atIndex + 1);
            var digits = 0;
            while (digits < rawName.Length && char.IsDigit(rawName[rawName.Length - 1 - digits]))
            {
                digits++;
            }

            if (digits == 0 || !int.TryParse(rawName.Substring(rawName.Length - digits), out index))
            {
                return false;
            }

            localName = rawName.Substring(0, rawName.Length - digits);
            return localName.Length > 0;
        }

        /// <summary>
        /// 判断节点是否为数组节点。
        /// </summary>
        /// <param name="nodeName">节点名。</param>
        /// <returns>是数组节点为真。</returns>
        private static bool IsArrayNode(string nodeName)
        {
            return TryParseArrayNode(nodeName, out _, out _, out _);
        }

        /// <summary>
        /// 按 Kind 解析契约映射。
        /// </summary>
        /// <param name="kind">节点 Kind。</param>
        /// <param name="node">节点。</param>
        /// <param name="component">来源组件。</param>
        /// <param name="contract">契约类型。</param>
        /// <param name="suffix">字段后缀。</param>
        /// <returns>命中映射为真。</returns>
        private static bool TryResolveControl(string kind, GameObject node, out Component component,
            out Type contract, out string suffix)
        {
            component = null;
            contract = null;
            suffix = null;
            if (node == null)
            {
                return false;
            }

            switch (kind)
            {
                case "Text":
                    component = node.GetComponent<Text>();
                    contract = typeof(ITextView);
                    suffix = "Label";
                    break;
                case "Image":
                    component = node.GetComponent<Image>();
                    contract = typeof(IImageView);
                    suffix = "Image";
                    break;
                case "Button":
                    component = node.GetComponent<Button>();
                    contract = typeof(IButtonView);
                    suffix = "Button";
                    break;
                case "Input":
                    component = node.GetComponent<InputField>();
                    contract = typeof(IInputView);
                    suffix = "Input";
                    break;
                case "List":
                    component = node.GetComponent<UGUIListView>();
                    contract = typeof(IListView);
                    suffix = "List";
                    break;
                default:
                    return false;
            }

            return component != null;
        }

        /// <summary>
        /// 复数化字段后缀。
        /// </summary>
        /// <param name="suffix">单数后缀。</param>
        /// <returns>复数后缀。</returns>
        private static string Pluralize(string suffix)
        {
            return suffix + "s";
        }
    }
}
