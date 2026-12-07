using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.Editor
{
    /// <summary>
    /// Save 域清单条目：声明式注册的序列化后端。BackendId 为运行期实例读数，-1 = 实例化失败未解析（对账只对类型名）。
    /// </summary>
    [System.Serializable]
    public sealed class SaveBackendEntry
    {
        public string TypeName;
        public int BackendId;
    }

    /// <summary>
    /// Save 域清单条目：[SaveData] 块声明。
    /// </summary>
    [System.Serializable]
    public sealed class SaveDataTypeEntry
    {
        public string Key;
        public int Version;
        public string TypeName;
    }

    /// <summary>
    /// Save 域清单条目：迁移器（稳定 ID 的对账源）。MigratorId 空 = 实例化失败或未声明（对账按空 ID 过滤）。
    /// </summary>
    [System.Serializable]
    public sealed class MigratorEntry
    {
        public string TypeName;
        public string MigratorId;
        public int FromVersion;
        public int ToVersion;
    }

    /// <summary>
    /// 序列化基线清单 DTO：版本 + 采集时间 + 类型全名集合 + Save 域三段（零外部依赖，JsonUtility 可序列化）。
    /// </summary>
    [System.Serializable]
    public sealed class SerializationManifest
    {
        /// <summary>当前清单格式版本（格式变更时递增）。v3 起含 Save 域三段（后端 / [SaveData] / 迁移器稳定 ID）。</summary>
        public const int CURRENT_VERSION = 3;

        [SerializeField] private int m_Version;
        [SerializeField] private string m_GeneratedAt;
        [SerializeField] private string[] m_Types;
        [SerializeField] private SaveBackendEntry[] m_SaveBackends;
        [SerializeField] private SaveDataTypeEntry[] m_SaveDataTypes;
        [SerializeField] private MigratorEntry[] m_Migrators;

        /// <summary>
        /// 供 JsonUtility 反序列化用的无参构造。
        /// </summary>
        public SerializationManifest()
        {
            m_Types = new string[0];
            m_SaveBackends = new SaveBackendEntry[0];
            m_SaveDataTypes = new SaveDataTypeEntry[0];
            m_Migrators = new MigratorEntry[0];
        }

        /// <summary>
        /// 构造清单。
        /// </summary>
        public SerializationManifest(int version, string generatedAt, IEnumerable<string> types)
        {
            m_Version = version;
            m_GeneratedAt = generatedAt;
            m_Types = types == null ? new string[0] : new List<string>(types).ToArray();
            m_SaveBackends = new SaveBackendEntry[0];
            m_SaveDataTypes = new SaveDataTypeEntry[0];
            m_Migrators = new MigratorEntry[0];
        }

        /// <summary>
        /// 构造清单（全参：含 Save 域三段）。
        /// </summary>
        public SerializationManifest(int version, string generatedAt, IEnumerable<string> types,
            IEnumerable<SaveBackendEntry> saveBackends, IEnumerable<SaveDataTypeEntry> saveDataTypes, IEnumerable<MigratorEntry> migrators)
        {
            m_Version = version;
            m_GeneratedAt = generatedAt;
            m_Types = types == null ? new string[0] : new List<string>(types).ToArray();
            m_SaveBackends = saveBackends == null ? new SaveBackendEntry[0] : new List<SaveBackendEntry>(saveBackends).ToArray();
            m_SaveDataTypes = saveDataTypes == null ? new SaveDataTypeEntry[0] : new List<SaveDataTypeEntry>(saveDataTypes).ToArray();
            m_Migrators = migrators == null ? new MigratorEntry[0] : new List<MigratorEntry>(migrators).ToArray();
        }

        /// <summary>清单格式版本。</summary>
        public int Version => m_Version;

        /// <summary>采集时间（ISO 日期）。</summary>
        public string GeneratedAt => m_GeneratedAt;

        /// <summary>类型全名集合。</summary>
        public IReadOnlyList<string> Types => m_Types;

        /// <summary>Save 后端条目。</summary>
        public IReadOnlyList<SaveBackendEntry> SaveBackends => m_SaveBackends;

        /// <summary>[SaveData] 类型条目。</summary>
        public IReadOnlyList<SaveDataTypeEntry> SaveDataTypes => m_SaveDataTypes;

        /// <summary>迁移器条目。</summary>
        public IReadOnlyList<MigratorEntry> Migrators => m_Migrators;
    }

    /// <summary>
    /// 序列化清单生成器：采集类型全名并产出清单（采集源由调用方提供，本类不依赖资产导入时机）。
    /// </summary>
    public static class SerializationManifestScanner
    {
        /// <summary>基线清单在工程内的权威路径（相对工程根，随宿主工程入库）。</summary>
        /// <remarks>置于宿主 <c>Assets/Settings/Framework/Editor</c>（Editor 目录不入包体）：各项目按自身声明面迭代基线，框架包不承载项目级快照。</remarks>
        public const string BASELINE_PATH = "Assets/Settings/Framework/Editor/serialization-manifest.baseline.json";

        /// <summary>
        /// 由类型名集合生成规范清单（去重、排序；Save 域三段按类型名排序）。
        /// </summary>
        public static SerializationManifest BuildManifest(
            IEnumerable<string> types, string generatedAt,
            IReadOnlyList<SaveBackendEntry> saveBackends = null,
            IReadOnlyList<SaveDataTypeEntry> saveDataTypes = null,
            IReadOnlyList<MigratorEntry> migrators = null)
        {
            if (types == null)
            {
                throw new System.ArgumentNullException(nameof(types));
            }

            var unique = new System.Collections.Generic.SortedSet<string>(
                types, System.StringComparer.Ordinal);
            return new SerializationManifest(SerializationManifest.CURRENT_VERSION, generatedAt, unique,
                CopySorted(saveBackends, (a, b) => System.StringComparer.Ordinal.Compare(a.TypeName, b.TypeName)),
                CopySorted(saveDataTypes, (a, b) => System.StringComparer.Ordinal.Compare(a.TypeName, b.TypeName)),
                CopySorted(migrators, (a, b) => System.StringComparer.Ordinal.Compare(a.TypeName, b.TypeName)));
        }

        /// <summary>
        /// 拷贝并排序（null 视为空集合）。
        /// </summary>
        private static List<T> CopySorted<T>(IEnumerable<T> source, System.Comparison<T> comparison)
        {
            var list = source == null ? new List<T>() : new List<T>(source);
            list.Sort(comparison);
            return list;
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
        /// 采集声明式注册的存档序列化后端（清单扩展：[RegisterSerializer] 声明面）。
        /// </summary>
        /// <remarks>BackendId 由实例读出（序列化器契约无状态、须无参构造）；实例化失败记 -1，对账只对类型名。</remarks>
        public static IReadOnlyList<SaveBackendEntry> CollectSaveBackends()
        {
            var result = new List<SaveBackendEntry>();
            foreach (System.Type type in UnityEditor.TypeCache.GetTypesWithAttribute<Moirai.Atropos.Save.RegisterSerializerAttribute>())
            {
                if (type.IsAbstract || type.IsInterface || string.IsNullOrEmpty(type.FullName) || IsTestAssembly(type))
                {
                    continue;
                }

                int backendId = -1;
                try
                {
                    if (System.Activator.CreateInstance(type) is Moirai.Atropos.Save.ISaveSerializer instance)
                    {
                        backendId = instance.BackendId;
                    }
                }
                catch (System.Exception)
                {
                    // 实例化失败只记类型名（对账不依赖 ID 读数）
                }

                result.Add(new SaveBackendEntry { TypeName = type.FullName, BackendId = backendId });
            }

            result.Sort((a, b) => System.StringComparer.Ordinal.Compare(a.TypeName, b.TypeName));
            return result;
        }

        /// <summary>
        /// 采集 [SaveData] 存档块声明类型（清单扩展）。
        /// </summary>
        public static IReadOnlyList<SaveDataTypeEntry> CollectSaveDataTypes()
        {
            var result = new List<SaveDataTypeEntry>();
            foreach (System.Type type in UnityEditor.TypeCache.GetTypesWithAttribute<Moirai.Atropos.Save.SaveDataAttribute>())
            {
                if (type.IsAbstract || type.IsInterface || string.IsNullOrEmpty(type.FullName) || IsTestAssembly(type))
                {
                    continue;
                }

                var attribute = (Moirai.Atropos.Save.SaveDataAttribute)System.Attribute.GetCustomAttribute(
                    type, typeof(Moirai.Atropos.Save.SaveDataAttribute));
                if (attribute == null)
                {
                    continue;
                }

                result.Add(new SaveDataTypeEntry { Key = attribute.Key, Version = attribute.Version, TypeName = type.FullName });
            }

            result.Sort((a, b) => System.StringComparer.Ordinal.Compare(a.TypeName, b.TypeName));
            return result;
        }

        /// <summary>
        /// 采集存档迁移器实现（清单扩展；稳定 ID 的对账源）。
        /// </summary>
        /// <remarks>MigratorId 由实例读出（迁移器契约须无参构造）；实例化失败或未声明为空，对账按空 ID 过滤。</remarks>
        public static IReadOnlyList<MigratorEntry> CollectSaveMigrators()
        {
            var result = new List<MigratorEntry>();
            foreach (System.Type type in UnityEditor.TypeCache.GetTypesDerivedFrom<Moirai.Atropos.Save.ISaveMigrator>())
            {
                if (type.IsAbstract || type.IsInterface || type.ContainsGenericParameters ||
                    string.IsNullOrEmpty(type.FullName) || IsTestAssembly(type))
                {
                    continue;
                }

                string migratorId = null;
                int fromVersion = 0;
                int toVersion = 0;
                int priority = 0;
                try
                {
                    if (System.Activator.CreateInstance(type) is Moirai.Atropos.Save.ISaveMigrator instance)
                    {
                        fromVersion = instance.FromVersion;
                        toVersion = instance.ToVersion;
                        priority = instance.Priority;
                        // 采集实际生效 ID（含默认的 {From}>{To}#{Priority} 兜底），与运行期历史同一身份
                        migratorId = Moirai.Atropos.Save.SaveMigrationManager.ResolveMigratorId(
                            fromVersion, toVersion, priority, instance.MigratorId);
                    }
                }
                catch (System.Exception)
                {
                    // 实例化失败只记类型名
                }

                result.Add(new MigratorEntry { TypeName = type.FullName, MigratorId = migratorId, FromVersion = fromVersion, ToVersion = toVersion });
            }

            result.Sort((a, b) => System.StringComparer.Ordinal.Compare(a.TypeName, b.TypeName));
            return result;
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
        /// 采集序列化候选类型（程序集短名 → 类型全名集合），供 link.xml 按类型验证实际保留。
        /// </summary>
        /// <remarks>与 <see cref="CollectRequiredAssemblies"/> 同源同判据，只是保留类型粒度而非投影到程序集。</remarks>
        /// <returns>程序集短名到候选类型全名的映射。</returns>
        public static IReadOnlyDictionary<string, IReadOnlyList<string>> CollectRequiredTypesByAssembly()
        {
            CollectPersistedTypes(out _, out HashSet<Type> candidates);
            HashSet<string> editorOnlyAssemblies = CollectEditorOnlyAssemblyNames();
            var result = new Dictionary<string, List<string>>(System.StringComparer.Ordinal);
            foreach (Type type in candidates)
            {
                string assemblyName = type.Assembly.GetName().Name;
                if (string.IsNullOrEmpty(assemblyName) || editorOnlyAssemblies.Contains(assemblyName) ||
                    string.IsNullOrEmpty(type.FullName))
                {
                    continue;
                }

                if (!result.TryGetValue(assemblyName, out List<string> names))
                {
                    names = new List<string>();
                    result.Add(assemblyName, names);
                }

                names.Add(type.FullName);
            }

            var ordered = new Dictionary<string, IReadOnlyList<string>>(System.StringComparer.Ordinal);
            foreach (KeyValuePair<string, List<string>> pair in result)
            {
                pair.Value.Sort(System.StringComparer.Ordinal);
                ordered.Add(pair.Key, pair.Value);
            }

            return ordered;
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

                    Type fieldType = GetSerializeReferenceElementType(field.FieldType);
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

        /// <summary>
        /// 取 [SerializeReference] 字段的持久化元素类型：数组与常见泛型集合展开到元素类型，其余原样返回。
        /// </summary>
        /// <remarks>
        /// Unity 序列化 List&lt;T&gt; 时真正被 [SerializeReference] 持有的是元素，不是集合本身； <br />
        /// 不展开会把集合类型当契约去扫派生，实际后端漏进不了清单。
        /// </remarks>
        /// <param name="fieldType">字段声明类型。</param>
        /// <returns>元素类型；无法确定时返回 <c>null</c>。</returns>
        internal static Type GetSerializeReferenceElementType(Type fieldType)
        {
            if (fieldType == null)
            {
                return null;
            }

            if (fieldType.IsArray)
            {
                return fieldType.GetElementType();
            }

            if (!fieldType.IsGenericType)
            {
                return fieldType;
            }

            Type definition = fieldType.GetGenericTypeDefinition();
            if (definition == typeof(List<>) || definition == typeof(IList<>) ||
                definition == typeof(IReadOnlyList<>) || definition == typeof(ICollection<>) ||
                definition == typeof(IReadOnlyCollection<>) || definition == typeof(IEnumerable<>))
            {
                return fieldType.GetGenericArguments()[0];
            }

            return fieldType;
        }

        /// <summary>
        /// 列出类型自声明与继承而来的引用字段：私有字段只挂在声明它的那一层，须沿基类链逐级取。
        /// </summary>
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

        /// <summary>
        /// 只在编辑器编译的脚本程序集名：编辑器编译集减去玩家编译集，预编译 DLL 两边都不在、不算。
        /// </summary>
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

        /// <summary>
        /// 能否作为基线条目：可落盘的具体生产类型。
        /// </summary>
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
