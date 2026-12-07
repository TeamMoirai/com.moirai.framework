using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.Editor
{
    /// <summary>
    /// 设置资产后端引用扫描：遍历工程内全部 <c>[FrameworkSetting]</c> 资产，报出必填却读成 null 的托管引用。
    /// </summary>
    /// <remarks>
    /// <c>[SerializeReference]</c> 记录的类型找不到时 Unity 不报错，只把引用读成 null——服务照常初始化，之后每次取用都打在空后端上。 <br />
    /// 必填判据取代码初值：设置上的引用字段一律必填；后端内部的引用字段初值非 null 才必填（压缩提供方这类可选件初值即 null，不计）。
    /// </remarks>
    public static class SerializationSettingsAssetScanner
    {
        /// <summary>下钻深度上限：设置到最深的可选件远不到这里，超出只可能是对象图成环。</summary>
        private const int MAX_DEPTH = 16;

        /// <summary>
        /// 遍历工程内全部设置资产，采集必填却为 null 的后端引用。
        /// </summary>
        public static IReadOnlyList<NullBackendFinding> CollectNullBackends()
        {
            var findings = new List<NullBackendFinding>();
            foreach (Type hostType in TypeCache.GetTypesWithAttribute<FrameworkSettingAttribute>())
            {
                if (hostType.IsAbstract || !typeof(ScriptableObject).IsAssignableFrom(hostType))
                {
                    continue;
                }

                foreach (string guid in AssetDatabase.FindAssets("t:" + hostType.Name))
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                    UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath(assetPath, hostType);
                    if (asset != null)
                    {
                        CollectNullBackends(asset, assetPath, CreateDefaults, findings);
                    }
                }
            }

            return findings;
        }

        /// <summary>
        /// 自根对象逐层下钻引用字段（纯逻辑：根与初值构造器由调用方给出）。
        /// </summary>
        /// <param name="root">设置资产，或任一充当根的对象。</param>
        /// <param name="assetPath">发现归属的资产路径。</param>
        /// <param name="createDefaults">按运行期类型造一份只跑过字段初值的实例，供必填判定；造不出返回 null。</param>
        /// <param name="findings">发现追加到这里。</param>
        internal static void CollectNullBackends(
            object root, string assetPath, Func<Type, object> createDefaults, List<NullBackendFinding> findings)
        {
            Walk(root, assetPath, string.Empty, createDefaults, findings, new HashSet<object>(ReferenceComparer<object>.Instance), 0);
        }

        /// <summary>
        /// 下钻一个持有引用字段的对象：根上的引用一律必填，其余按代码初值判。
        /// </summary>
        private static void Walk(
            object holder, string assetPath, string path, Func<Type, object> createDefaults,
            List<NullBackendFinding> findings, HashSet<object> visited, int depth)
        {
            if (depth > MAX_DEPTH || !visited.Add(holder))
            {
                return;
            }

            bool isRoot = depth == 0;
            object defaults = isRoot ? null : createDefaults(holder.GetType());
            foreach (FieldInfo field in SerializationManifestScanner.EnumerateSerializeReferenceFields(holder.GetType()))
            {
                if (!Attribute.IsDefined(field, typeof(SerializeReference)))
                {
                    continue;
                }

                bool isRequired = isRoot || (defaults != null && field.GetValue(defaults) != null);
                string fieldPath = path + field.Name;
                if (field.FieldType.IsArray)
                {
                    var items = (Array)field.GetValue(holder);
                    for (int i = 0; items != null && i < items.Length; i++)
                    {
                        Visit(items.GetValue(i), fieldPath + "[" + i + "]", isRequired, assetPath, createDefaults, findings, visited, depth);
                    }

                    continue;
                }

                // List<T> 等泛型集合与数组同待遇：逐元素下钻具体后端与嵌套引用，null 元素同样计入必填判据
                if (field.GetValue(holder) is System.Collections.IEnumerable sequence && !(field.GetValue(holder) is string))
                {
                    int index = 0;
                    foreach (object item in sequence)
                    {
                        Visit(item, fieldPath + "[" + index + "]", isRequired, assetPath, createDefaults, findings, visited, depth);
                        index++;
                    }

                    continue;
                }

                Visit(field.GetValue(holder), fieldPath, isRequired, assetPath, createDefaults, findings, visited, depth);
            }
        }

        private static void Visit(
            object value, string referencePath, bool isRequired, string assetPath, Func<Type, object> createDefaults,
            List<NullBackendFinding> findings, HashSet<object> visited, int depth)
        {
            if (value == null)
            {
                if (isRequired)
                {
                    findings.Add(new NullBackendFinding(assetPath, referencePath, true));
                }

                return;
            }

            Walk(value, assetPath, referencePath + ".", createDefaults, findings, visited, depth + 1);
        }

        /// <summary>
        /// 造一份只跑过字段初值的实例；后端带无参构造是 <c>[SerializeReference]</c> 的既定前提，造不出按无法判定处理。
        /// </summary>
        private static object CreateDefaults(Type type)
        {
            try
            {
                return Activator.CreateInstance(type, nonPublic: true);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
