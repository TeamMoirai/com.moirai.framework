using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Moirai.Atropos.UI.UGUI;
using Moirai.Atropos.UI.UGUI.Binding;
using UIBindData = Moirai.Atropos.UI.UGUI.Binding.UIBindData;
using Moirai.Atropos.UI.Editor.UIGenerator;
using UnityEngine;

namespace Moirai.Atropos.UI.Editor.UIGenerator
{
    /// <summary>
    /// 视图绑定收集器：按生成设置里的元素前缀、分隔符与排除词，从 Prefab 层级收集绑定字段。
    /// </summary>
    /// <remarks>
    /// 产物直接是发射器使用的 <see cref="UIBindData"/>（契约类型、序列化类型、来源组件、数组与 Widget 标记）。 <br />
    /// 节点约定：<c>前缀@本地名</c>（多前缀用配置的分隔符，如 <c>Text#Tmp@Name</c>）；
    /// 数组节点以配置的数组前缀开头并以 <c>*序号</c> 结尾（如 <c>*Btn@Tab*0</c>）；Widget 根节点为 <c>{类名}@{实例段}</c>。
    /// </remarks>
    public static class UIViewBindCollector
    {
        /// <summary>已处理的数组组，避免同组重复展开。</summary>
        private static readonly HashSet<string> s_ArrayGroups = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>组件类型名解析缓存。</summary>
        private static readonly Dictionary<string, Type> s_ComponentTypes = new Dictionary<string, Type>(StringComparer.Ordinal);

        /// <summary>
        /// 清空本次收集状态（类型缓存跨次复用）。
        /// </summary>
        public static void Reset()
        {
            s_ArrayGroups.Clear();
        }

        /// <summary>
        /// 收集根节点下的全部绑定字段。
        /// </summary>
        /// <param name="root">视图根节点。</param>
        /// <returns>绑定条目（顺序为层级顺序，发射器会再排序）。</returns>
        public static List<UIBindData> Collect(GameObject root)
        {
            var results = new List<UIBindData>(32);
            if (root == null)
            {
                return results;
            }

            CollectChildren(root.transform, root.transform, results);
            return results;
        }

        /// <summary>
        /// 递归收集子节点。
        /// </summary>
        /// <param name="parent">当前父节点。</param>
        /// <param name="root">视图根（数组组按根去重）。</param>
        /// <param name="results">收集结果。</param>
        private static void CollectChildren(Transform parent, Transform root, List<UIBindData> results)
        {
            for (var i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child == null || ShouldSkip(child))
                {
                    continue;
                }

                if (child.GetComponent<UIBindComponent>() != null)
                {
                    CollectWidget(child, results);
                    continue;
                }

                if (IsArrayNode(child.name))
                {
                    CollectArrayGroup(child, root, results);
                    continue;
                }

                CollectSingle(child, results);
                CollectChildren(child, root, results);
            }
        }

        /// <summary>
        /// 节点名是否命中排除关键字。
        /// </summary>
        /// <param name="child">节点。</param>
        /// <returns>跳过为真。</returns>
        private static bool ShouldSkip(Transform child)
        {
            var keywords = UIBindGeneratorSettings.ExcludeKeywords;
            if (keywords == null)
            {
                return false;
            }

            for (var i = 0; i < keywords.Length; i++)
            {
                if (!string.IsNullOrEmpty(keywords[i])
                    && child.name.IndexOf(keywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 节点名是否以数组前缀开头。
        /// </summary>
        /// <param name="nodeName">节点名。</param>
        /// <returns>数组节点为真。</returns>
        private static bool IsArrayNode(string nodeName)
        {
            var prefix = UIBindGeneratorSettings.ArrayComSplitName;
            return !string.IsNullOrEmpty(prefix) && nodeName.StartsWith(prefix, StringComparison.Ordinal);
        }

        /// <summary>
        /// 收集单控件节点（含多前缀定义）。
        /// </summary>
        /// <param name="node">节点。</param>
        /// <param name="results">收集结果。</param>
        private static void CollectSingle(Transform node, List<UIBindData> results)
        {
            var parts = SplitDefinition(node.name);
            if (parts == null)
            {
                return;
            }

            for (var i = 0; i < parts.Length; i++)
            {
                var kind = parts[i];
                if (string.IsNullOrEmpty(kind))
                {
                    continue;
                }

                var configured = ResolveComponentType(kind);
                if (configured == typeof(GameObject))
                {
                    var goFieldName = PublicFieldName(FieldName(kind, node.name, EBindType.None));
                    if (Exists(results, goFieldName))
                    {
                        Debug.LogError($"字段 '{goFieldName}' 重复生成，请检查节点命名。");
                        continue;
                    }

                    results.Add(new UIBindData(goFieldName, null, typeof(GameObject),
                        new UnityEngine.Object[] { node.gameObject }, false, false, LocalName(node.name)));
                    continue;
                }

                if (configured == null || !TryResolveComponent(node.gameObject, configured, out var component))
                {
                    if (configured != null)
                    {
                        Debug.LogError($"{node.name} 缺少组件 {configured.FullName}。");
                    }

                    continue;
                }

                component = PreferLocalizedText(node.gameObject, component);
                var fieldName = PublicFieldName(FieldName(kind, node.name, EBindType.None));
                if (Exists(results, fieldName))
                {
                    Debug.LogError($"字段 '{fieldName}' 重复生成，请检查节点命名。");
                    continue;
                }

                var serializedType = component.GetType();
                results.Add(new UIBindData(fieldName, UIBinderContractResolver.Resolve(serializedType),
                    serializedType, new[] { component }, false, false, LocalName(node.name)));
            }
        }

        /// <summary>
        /// 收集 Widget 根节点（不递归其子树）。
        /// </summary>
        /// <param name="node">Widget 节点。</param>
        /// <param name="results">收集结果。</param>
        private static void CollectWidget(Transform node, List<UIBindData> results)
        {
            var component = node.GetComponent<UIBindComponent>();
            if (component == null)
            {
                Debug.LogError($"{node.name} 标记为 Widget，但缺少 UIBindComponent。");
                return;
            }

            var atIndex = node.name.IndexOf('@');
            var classPart = atIndex > 0 ? node.name.Substring(0, atIndex) : node.name;
            var fieldName = PublicFieldName(FieldName(classPart, node.name, EBindType.Widget));
            if (Exists(results, fieldName))
            {
                Debug.LogError($"字段 '{fieldName}' 重复生成，请检查节点命名。");
                return;
            }

            var type = component.GetType();
            results.Add(new UIBindData(fieldName, type, type, new[] { component }, false, true, LocalName(node.name)));
        }

        /// <summary>
        /// 收集一个数组组（同组的全部序号节点）。
        /// </summary>
        /// <param name="node">触发节点。</param>
        /// <param name="root">视图根。</param>
        /// <param name="results">收集结果。</param>
        private static void CollectArrayGroup(Transform node, Transform root, List<UIBindData> results)
        {
            if (!TryGetGroupName(node.name, out var groupName))
            {
                return;
            }

            var groupKey = UnityUtility.GetObjectEntityId(root) + "::" + groupName;
            if (!s_ArrayGroups.Add(groupKey))
            {
                return;
            }

            var members = new List<Transform>();
            for (var i = 0; i < root.childCount; i++)
            {
                var sibling = root.GetChild(i);
                if (sibling != null && TryGetGroupName(sibling.name, out var candidate)
                    && string.Equals(candidate, groupName, StringComparison.Ordinal)
                    && ExtractIndex(sibling.name).HasValue)
                {
                    members.Add(sibling);
                }
            }

            if (members.Count == 0)
            {
                return;
            }

            members = members.OrderBy(member => ExtractIndex(member.name) ?? int.MaxValue).ToList();
            var parts = SplitDefinition(groupName);
            if (parts == null)
            {
                return;
            }

            for (var i = 0; i < parts.Length; i++)
            {
                var kind = parts[i];
                if (string.IsNullOrEmpty(kind))
                {
                    continue;
                }

                var configured = ResolveComponentType(kind);
                if (configured == null)
                {
                    continue;
                }

                if (configured == typeof(GameObject))
                {
                    var objects = new UnityEngine.Object[members.Count];
                    for (var j = 0; j < members.Count; j++)
                    {
                        objects[j] = members[j].gameObject;
                    }

                    var goFieldName = PublicFieldName(FieldName(kind, groupName, EBindType.ListCom));
                    if (Exists(results, goFieldName))
                    {
                        Debug.LogError($"字段 '{goFieldName}' 重复生成，请检查节点命名。");
                        continue;
                    }

                    results.Add(new UIBindData(goFieldName, null, typeof(GameObject).MakeArrayType(),
                        objects, true, false, LocalName(groupName)));
                    continue;
                }

                var components = new List<Component>(members.Count);
                var elementTypes = new List<Type>(members.Count);
                for (var j = 0; j < members.Count; j++)
                {
                    if (TryResolveComponent(members[j].gameObject, configured, out var component))
                    {
                        component = PreferLocalizedText(members[j].gameObject, component);
                        components.Add(component);
                        elementTypes.Add(component.GetType());
                    }
                    else
                    {
                        Debug.LogError($"{members[j].name} 缺少组件 {configured.FullName}。");
                    }
                }

                if (components.Count == 0)
                {
                    continue;
                }

                var elementType = ResolveElementType(configured, elementTypes);
                var fieldName = PublicFieldName(FieldName(kind, groupName, EBindType.ListCom));
                if (Exists(results, fieldName))
                {
                    Debug.LogError($"字段 '{fieldName}' 重复生成，请检查节点命名。");
                    continue;
                }

                results.Add(new UIBindData(fieldName, UIBinderContractResolver.Resolve(elementType),
                    elementType.MakeArrayType(), components.ToArray(), true, false, LocalName(groupName)));
            }
        }

        /// <summary>
        /// 生成字段名：<c>m_{前缀}{后缀}{List?}</c>。
        /// </summary>
        /// <param name="kind">元素前缀。</param>
        /// <param name="nodeName">节点名。</param>
        /// <param name="array">是否数组。</param>
        /// <returns>序列化字段名。</returns>
        private static string FieldName(string kind, string nodeName, EBindType bindType)
        {
            var formatter = UIBindGeneratorSettings.IdentifierFormatter;
            if (formatter != null)
            {
                var serialized = formatter.GetPrivateComponentName(kind, nodeName, bindType);
                if (!string.IsNullOrEmpty(serialized))
                {
                    return serialized;
                }
            }

            var endIndex = nodeName.IndexOf('@');
            var suffix = endIndex >= 0 ? nodeName.Substring(endIndex + 1) : nodeName;
            var listSuffix = bindType == EBindType.ListCom ? "List" : string.Empty;
            return $"m_{Normalize(kind)}{Normalize(suffix)}{listSuffix}";
        }

        /// <summary>
        /// 去掉 <c>m_</c> 与非法字符，得到公共字段名。
        /// </summary>
        /// <param name="serializedName">序列化字段名。</param>
        /// <returns>公共字段名。</returns>
        private static string PublicFieldName(string serializedName)
        {
            var name = serializedName.StartsWith("m_", StringComparison.Ordinal)
                ? serializedName.Substring(2)
                : serializedName;
            var builder = new StringBuilder(name.Length);
            foreach (var character in name)
            {
                if (char.IsLetterOrDigit(character) || character == '_')
                {
                    builder.Append(character);
                }
            }

            var result = builder.ToString();
            if (result.Length == 0)
            {
                return "Field";
            }

            return char.IsDigit(result[0]) ? "_" + result : result;
        }

        /// <summary>
        /// 取节点本地名（@ 后段，去掉数组序号）。
        /// </summary>
        /// <param name="nodeName">节点名。</param>
        /// <returns>本地名。</returns>
        private static string LocalName(string nodeName)
        {
            var endIndex = nodeName.IndexOf('@');
            var local = endIndex >= 0 ? nodeName.Substring(endIndex + 1) : nodeName;
            var starIndex = local.LastIndexOf('*');
            if (starIndex > 0 && int.TryParse(local.Substring(starIndex + 1), out _))
            {
                local = local.Substring(0, starIndex);
            }

            return Normalize(local);
        }

        /// <summary>
        /// 拆分节点定义：<c>前缀[分隔符前缀…]@本地名</c>。
        /// </summary>
        /// <param name="nodeName">节点名。</param>
        /// <returns>前缀数组；非绑定节点为 null。</returns>
        private static string[] SplitDefinition(string nodeName)
        {
            var endIndex = nodeName.IndexOf('@');
            if (endIndex <= 0)
            {
                return null;
            }

            var definition = nodeName.Substring(0, endIndex);
            var split = UIBindGeneratorSettings.ComCheckSplitName;
            return string.IsNullOrEmpty(split)
                ? new[] { definition }
                : definition.Split(new[] { split }, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>
        /// 取数组组名（去掉前后数组前缀与序号）。
        /// </summary>
        /// <param name="nodeName">节点名。</param>
        /// <param name="groupName">组名。</param>
        /// <returns>命中为真。</returns>
        private static bool TryGetGroupName(string nodeName, out string groupName)
        {
            groupName = null;
            var prefix = UIBindGeneratorSettings.ArrayComSplitName;
            if (string.IsNullOrEmpty(nodeName) || string.IsNullOrEmpty(prefix))
            {
                return false;
            }

            var first = nodeName.IndexOf(prefix, StringComparison.Ordinal);
            var last = nodeName.LastIndexOf(prefix, StringComparison.Ordinal);
            if (first < 0 || last <= first)
            {
                return false;
            }

            groupName = nodeName.Substring(first + prefix.Length, last - (first + prefix.Length));
            return !string.IsNullOrEmpty(groupName);
        }

        /// <summary>
        /// 取数组序号。
        /// </summary>
        /// <param name="nodeName">节点名。</param>
        /// <returns>序号；非数组节点为 null。</returns>
        private static int? ExtractIndex(string nodeName)
        {
            var prefix = UIBindGeneratorSettings.ArrayComSplitName;
            if (string.IsNullOrEmpty(nodeName) || string.IsNullOrEmpty(prefix))
            {
                return null;
            }

            var last = nodeName.LastIndexOf(prefix, StringComparison.Ordinal);
            if (last < 0)
            {
                return null;
            }

            return int.TryParse(nodeName.Substring(last + prefix.Length), out var index) ? index : (int?)null;
        }

        /// <summary>
        /// 按元素前缀解析组件类型（长前缀优先）。
        /// </summary>
        /// <param name="kind">元素前缀。</param>
        /// <returns>组件类型；未配置为 null。</returns>
        private static Type ResolveComponentType(string kind)
        {
            var configs = UIBindGeneratorSettings.UIElementRegexConfigs;
            if (configs == null)
            {
                return null;
            }

            var typeName = configs
                .Where(pair => pair != null && !string.IsNullOrEmpty(pair.UIElementRegex))
                .OrderByDescending(pair => pair.UIElementRegex.Length)
                .FirstOrDefault(pair => kind.StartsWith(pair.UIElementRegex, StringComparison.Ordinal))
                ?.ComponentType;
            if (string.IsNullOrWhiteSpace(typeName))
            {
                return null;
            }

            if (s_ComponentTypes.TryGetValue(typeName, out var cached))
            {
                return cached;
            }

            var resolved = ResolveConfiguredType(typeName);
            if (resolved == null)
            {
                Debug.LogError($"UIViewBindCollector: 无法解析组件类型 '{typeName}'（来自前缀 '{kind}'）。");
                return null;
            }

            s_ComponentTypes[typeName] = resolved;
            return resolved;
        }

        /// <summary>
        /// 解析配置里的组件类型名（全名优先，其次唯一简称）。
        /// </summary>
        /// <param name="typeName">类型名。</param>
        /// <returns>组件类型。</returns>
        private static Type ResolveConfiguredType(string typeName)
        {
            if (typeName == nameof(GameObject))
            {
                return typeof(GameObject);
            }

            var direct = AssemblyUtility.GetType(typeName);
            if (direct != null && typeof(Component).IsAssignableFrom(direct))
            {
                return direct;
            }

            // 生成器的类型回退扫描（过时说明允许的编辑器场景）
#pragma warning disable CS0618
            return AssemblyUtility.GetTypes()
                .Where(type => type != null && !type.IsAbstract && !type.IsInterface)
                .Where(type => typeof(Component).IsAssignableFrom(type))
                .Where(type => string.Equals(type.FullName, typeName, StringComparison.Ordinal)
                               || string.Equals(type.Name, typeName, StringComparison.Ordinal))
                .OrderBy(type => string.Equals(type.FullName, typeName, StringComparison.Ordinal) ? 0 : 1)
                .ThenBy(type => string.Equals(type.Namespace, "UnityEngine.UI", StringComparison.Ordinal) ? 0 : 1)
                .ThenBy(type => type.FullName, StringComparer.Ordinal)
                .FirstOrDefault();
#pragma warning restore CS0618
        }

        /// <summary>
        /// 取节点上可赋给配置类型的组件。
        /// </summary>
        /// <param name="source">节点。</param>
        /// <param name="configured">配置类型。</param>
        /// <param name="component">命中的组件。</param>
        /// <returns>命中为真。</returns>
        private static bool TryResolveComponent(GameObject source, Type configured, out Component component)
        {
            component = null;
            if (source == null || configured == null)
            {
                return false;
            }

            if (configured == typeof(GameObject))
            {
                return false;
            }

            component = source.GetComponent(configured);
            if (component != null)
            {
                return true;
            }

            var candidates = source.GetComponents<Component>();
            for (var i = 0; i < candidates.Length; i++)
            {
                if (candidates[i] != null && configured.IsInstanceOfType(candidates[i]))
                {
                    component = candidates[i];
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 文本节点优先取本地化承载组件（UILabel*）。
        /// </summary>
        /// <param name="source">节点。</param>
        /// <param name="component">已解析组件。</param>
        /// <returns>最终组件。</returns>
        private static Component PreferLocalizedText(GameObject source, Component component)
        {
            if (component == null || component.GetType().Name != "TextMeshProUGUI")
            {
                return component;
            }

            var candidates = source.GetComponents<Component>();
            for (var i = 0; i < candidates.Length; i++)
            {
                if (candidates[i] != null && candidates[i].GetType().Name.StartsWith("UILabel", StringComparison.Ordinal))
                {
                    return candidates[i];
                }
            }

            return component;
        }

        /// <summary>
        /// 数组元素类型：同类取该类，混合取公共组件基类。
        /// </summary>
        /// <param name="configured">配置类型。</param>
        /// <param name="elementTypes">实际类型集合。</param>
        /// <returns>元素类型。</returns>
        private static Type ResolveElementType(Type configured, List<Type> elementTypes)
        {
            var distinct = elementTypes.Where(type => type != null).Distinct().ToList();
            if (distinct.Count == 0)
            {
                return configured;
            }

            if (distinct.Count == 1)
            {
                return distinct[0];
            }

            var candidate = distinct[0];
            while (candidate != null && candidate != typeof(object))
            {
                if (typeof(Component).IsAssignableFrom(candidate)
                    && distinct.All(type => candidate.IsAssignableFrom(type)))
                {
                    return candidate;
                }

                candidate = candidate.BaseType;
            }

            return configured;
        }

        /// <summary>
        /// 规范化标识符片段（保留字母数字下划线）。
        /// </summary>
        /// <param name="value">原值。</param>
        /// <returns>片段。</returns>
        private static string Normalize(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            var parts = Regex.Split(value, "[^A-Za-z0-9_]+")
                .Where(part => !string.IsNullOrWhiteSpace(part));
            return string.Concat(parts);
        }

        /// <summary>
        /// 字段名是否已存在。
        /// </summary>
        /// <param name="data">已收集条目。</param>
        /// <param name="fieldName">字段名。</param>
        /// <returns>存在为真。</returns>
        private static bool Exists(List<UIBindData> data, string fieldName)
        {
            for (var i = 0; i < data.Count; i++)
            {
                if (string.Equals(data[i].FieldName, fieldName, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
