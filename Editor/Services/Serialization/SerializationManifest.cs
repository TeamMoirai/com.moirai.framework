using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.Editor
{
    /// <summary>
    /// 序列化基线清单 DTO：版本 + 采集时间 + 类型全名集合（零外部依赖，JsonUtility 可序列化）。
    /// </summary>
    [System.Serializable]
    public sealed class SerializationManifest
    {
        /// <summary>当前清单格式版本（格式变更时递增）。</summary>
        public const int CURRENT_VERSION = 2;

        [SerializeField] private int m_Version;
        [SerializeField] private string m_GeneratedAt;
        [SerializeField] private string[] m_Types;

        /// <summary>供 JsonUtility 反序列化用的无参构造。</summary>
        public SerializationManifest()
        {
            m_Types = new string[0];
        }

        /// <summary>构造清单。</summary>
        public SerializationManifest(int version, string generatedAt, IEnumerable<string> types)
        {
            m_Version = version;
            m_GeneratedAt = generatedAt;
            m_Types = types == null ? new string[0] : new List<string>(types).ToArray();
        }

        /// <summary>清单格式版本。</summary>
        public int Version => m_Version;

        /// <summary>采集时间（ISO 日期）。</summary>
        public string GeneratedAt => m_GeneratedAt;

        /// <summary>类型全名集合。</summary>
        public IReadOnlyList<string> Types => m_Types;
    }

    /// <summary>
    /// 序列化清单生成器：采集类型全名并产出清单（采集源由调用方提供，本类不依赖资产导入时机）。
    /// </summary>
    public static class SerializationManifestScanner
    {
        /// <summary>
        /// 基线清单在工程内的权威路径（相对工程根）。
        /// </summary>
        public const string BASELINE_PATH = "Packages/com.moirai.framework/Editor/Serialization/serialization-manifest.baseline.json";

        /// <summary>
        /// 由类型名集合生成规范清单（去重、排序）。
        /// </summary>
        public static SerializationManifest BuildManifest(IEnumerable<string> types, string generatedAt)
        {
            if (types == null)
            {
                throw new System.ArgumentNullException(nameof(types));
            }

            var unique = new System.Collections.Generic.SortedSet<string>(
                types, System.StringComparer.Ordinal);
            return new SerializationManifest(SerializationManifest.CURRENT_VERSION, generatedAt, unique);
        }

        /// <summary>
        /// 落盘清单（UTF-8，缩进）。
        /// </summary>
        public static void SaveManifest(SerializationManifest manifest, string path)
        {
            if (manifest == null)
            {
                throw new System.ArgumentNullException(nameof(manifest));
            }

            if (string.IsNullOrEmpty(path))
            {
                throw new System.ArgumentException("Path is required.", nameof(path));
            }

            string directory = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !System.IO.Directory.Exists(directory))
            {
                System.IO.Directory.CreateDirectory(directory);
            }

            System.IO.File.WriteAllText(path, UnityEngine.JsonUtility.ToJson(manifest, true), System.Text.Encoding.UTF8);
        }

        /// <summary>
        /// 读取清单；文件不存在返回 <c>null</c>（首次运行尚无基线）。
        /// </summary>
        public static SerializationManifest LoadManifest(string path)
        {
            if (!System.IO.File.Exists(path))
            {
                return null;
            }

            string json = System.IO.File.ReadAllText(path, System.Text.Encoding.UTF8);
            SerializationManifest manifest = UnityEngine.JsonUtility.FromJson<SerializationManifest>(json);
            if (manifest == null || manifest.Version <= 0)
            {
                throw new System.InvalidOperationException(
                    "Serialization baseline manifest is invalid: " + path);
            }

            return manifest;
        }

        /// <summary>
        /// 从 C# 声明采集：经 <c>[SerializeReference]</c> 链可达的全部类型——带引用字段的宿主，连同被引用字段的具体派生候选。
        /// </summary>
        /// <remarks>
        /// 自 <c>[FrameworkSetting]</c> 宿主逐层下钻：宿主的引用字段 → 字段类型的派生候选 → 候选自身的引用字段。 <br />
        /// 处理器内嵌持有的后端（密钥提供方、存储后端等）同样写进资产，改名一样失效，不能只扫宿主一层。 <br />
        /// 用 UnityEditor.TypeCache 取派生类型，避免 <c>Assembly.GetTypes()</c> 的部分加载异常； <br />
        /// 不用 <c>[Serializable]</c> 全集——那会带进编译器生成状态机，基线会退化成噪声集合。
        /// </remarks>
        public static IReadOnlyList<string> CollectDeclaredTypes()
        {
            CollectPersistedTypes(out HashSet<Type> hosts, out HashSet<Type> candidates);
            var result = new System.Collections.Generic.SortedSet<string>(System.StringComparer.Ordinal);
            foreach (Type type in hosts)
            {
                result.Add(type.FullName);
            }

            foreach (Type type in candidates)
            {
                result.Add(type.FullName);
            }

            return new System.Collections.Generic.List<string>(result);
        }

        /// <summary>
        /// 采集序列化基线候选类型所属的生产程序集短名集合（AOT 覆盖门禁的输入）。
        /// </summary>
        /// <remarks>
        /// 与 <see cref="CollectDeclaredTypes"/> 同源同判据，只是投影到程序集维度；只取派生候选——宿主是随资产引用的设置类型，候选靠托管引用反射还原，才需要 link.xml。 <br />
        /// 仅编辑器编译的程序集不进包，不在其列。
        /// </remarks>
        public static IReadOnlyList<string> CollectRequiredAssemblies()
        {
            CollectPersistedTypes(out _, out HashSet<Type> candidates);
            HashSet<string> editorOnlyAssemblies = CollectEditorOnlyAssemblyNames();
            var assemblies = new System.Collections.Generic.SortedSet<string>(System.StringComparer.Ordinal);
            foreach (Type type in candidates)
            {
                string assemblyName = type.Assembly.GetName().Name;
                if (!string.IsNullOrEmpty(assemblyName) && !editorOnlyAssemblies.Contains(assemblyName))
                {
                    assemblies.Add(assemblyName);
                }
            }

            return new System.Collections.Generic.List<string>(assemblies);
        }

        /// <summary>
        /// 自设置宿主逐层下钻，采集经 <c>[SerializeReference]</c> 链可达的类型。
        /// </summary>
        /// <param name="hosts">带引用字段（含继承而来）的类型。</param>
        /// <param name="candidates">被引用字段类型的具体派生候选。</param>
        private static void CollectPersistedTypes(out HashSet<Type> hosts, out HashSet<Type> candidates)
        {
            hosts = new HashSet<Type>();
            candidates = new HashSet<Type>();
            var scanned = new HashSet<Type>();
            var pending = new Queue<Type>();
            foreach (Type root in TypeCache.GetTypesWithAttribute<FrameworkSettingAttribute>())
            {
                if (!IsTestAssembly(root) && scanned.Add(root))
                {
                    pending.Enqueue(root);
                }
            }

            while (pending.Count > 0)
            {
                Type type = pending.Dequeue();
                foreach (FieldInfo field in EnumerateSerializeReferenceFields(type))
                {
                    if (!Attribute.IsDefined(field, typeof(SerializeReference)))
                    {
                        continue;
                    }

                    if (IsPersistable(type))
                    {
                        hosts.Add(type);
                    }

                    Type fieldType = field.FieldType.IsArray ? field.FieldType.GetElementType() : field.FieldType;
                    if (fieldType == null)
                    {
                        continue;
                    }

                    foreach (Type candidate in TypeCache.GetTypesDerivedFrom(fieldType))
                    {
                        if (IsPersistable(candidate))
                        {
                            candidates.Add(candidate);
                            if (scanned.Add(candidate))
                            {
                                pending.Enqueue(candidate);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>列出类型自声明与继承而来的引用字段：私有字段只挂在声明它的那一层，须沿基类链逐级取。</summary>
        internal static IEnumerable<FieldInfo> EnumerateSerializeReferenceFields(Type type)
        {
            for (Type current = type; current != null && current != typeof(object); current = current.BaseType)
            {
                foreach (FieldInfo field in current.GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (Attribute.IsDefined(field, typeof(SerializeReference)))
                    {
                        yield return field;
                    }
                }
            }
        }

        /// <summary>只在编辑器编译的脚本程序集名：编辑器编译集减去玩家编译集，预编译 DLL 两边都不在、不算。</summary>
        private static HashSet<string> CollectEditorOnlyAssemblyNames()
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnityEditor.Compilation.Assembly assembly in UnityEditor.Compilation.CompilationPipeline.GetAssemblies(
                UnityEditor.Compilation.AssembliesType.Editor))
            {
                names.Add(assembly.name);
            }

            foreach (UnityEditor.Compilation.Assembly assembly in UnityEditor.Compilation.CompilationPipeline.GetAssemblies(
                UnityEditor.Compilation.AssembliesType.Player))
            {
                names.Remove(assembly.name);
            }

            return names;
        }

        /// <summary>能否作为基线条目：可落盘的具体生产类型。</summary>
        private static bool IsPersistable(Type type)
        {
            return !type.IsAbstract && !type.IsInterface && !type.ContainsGenericParameters &&
                   !string.IsNullOrEmpty(type.FullName) &&
                   !Attribute.IsDefined(type, typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute)) &&
                   !IsTestAssembly(type);
        }

        /// <summary>
        /// 是否为测试程序集中的类型（测试桩只在 Editor 测试装配里存在，AOT 基线无需保留）。
        /// </summary>
        private static bool IsTestAssembly(System.Type type)
        {
            string assemblyName = type.Assembly.GetName().Name;
            return !string.IsNullOrEmpty(assemblyName) &&
                   (assemblyName.IndexOf(".Tests", System.StringComparison.Ordinal) >= 0 ||
                    assemblyName.IndexOf("Tests.", System.StringComparison.Ordinal) >= 0);
        }
    }
}
