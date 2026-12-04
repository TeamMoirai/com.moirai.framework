using System.Collections.Generic;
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
        /// 从 C# 声明采集：所有含 <c>[SerializeReference]</c> 字段的宿主类型 + 字段类型的具体派生候选。
        /// </summary>
        /// <remarks>
        /// 用 UnityEditor.TypeCache 取派生类型，避免 <c>Assembly.GetTypes()</c> 的部分加载异常； <br />
        /// 宿主类型一并纳入：宿主改名同样会让资产里的托管引用失效。
        /// </remarks>
        public static IReadOnlyList<string> CollectDeclaredTypes()
        {
            var result = new System.Collections.Generic.SortedSet<string>(System.StringComparer.Ordinal);
            var scannedFields = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);

            // 只以配置宿主为扫描起点：FrameworkSettings 派生（[FrameworkSetting]）+ GameAppSettings 等。
            // 不用 [Serializable] 全集——那会带进编译器生成状态机，基线会退化成噪声集合。
            var allTypes = new System.Collections.Generic.HashSet<System.Type>();
            foreach (System.Type t in UnityEditor.TypeCache.GetTypesWithAttribute<FrameworkSettingAttribute>())
            {
                allTypes.Add(t);
            }

            foreach (System.Type host in allTypes)
            {
                foreach (System.Reflection.FieldInfo field in host.GetFields(
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic))
                {
                    if (!System.Attribute.IsDefined(field, typeof(SerializeReference)))
                    {
                        continue;
                    }

                    string fieldKey = host.FullName + "." + field.Name;
                    if (!scannedFields.Add(fieldKey))
                    {
                        continue;
                    }

                    if (!string.IsNullOrEmpty(host.FullName))
                    {
                        result.Add(host.FullName);
                    }

                    System.Type fieldType = field.FieldType;
                    if (fieldType.IsArray)
                    {
                        fieldType = fieldType.GetElementType();
                    }

                    if (fieldType == null)
                    {
                        continue;
                    }

                    System.Collections.Generic.IEnumerable<System.Type> candidates =
                        UnityEditor.TypeCache.GetTypesDerivedFrom(fieldType);
                    foreach (System.Type candidate in candidates)
                    {
                        if (candidate.IsAbstract || candidate.IsInterface ||
                            candidate.ContainsGenericParameters || string.IsNullOrEmpty(candidate.FullName) ||
                            System.Attribute.IsDefined(candidate, typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute)) ||
                            IsTestAssembly(candidate))
                        {
                            continue;
                        }

                        result.Add(candidate.FullName);
                    }
                }
            }

            return new System.Collections.Generic.List<string>(result);
        }

        /// <summary>
        /// 采集序列化基线类型所属的生产程序集短名集合（AOT 覆盖门禁的输入）。
        /// </summary>
        /// <remarks>与 <see cref="CollectDeclaredTypes"/> 同源同判据，只是投影到程序集维度。</remarks>
        public static IReadOnlyList<string> CollectRequiredAssemblies()
        {
            var assemblies = new System.Collections.Generic.SortedSet<string>(System.StringComparer.Ordinal);
            var scannedFields = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);

            var allTypes = new System.Collections.Generic.HashSet<System.Type>();
            foreach (System.Type t in UnityEditor.TypeCache.GetTypesWithAttribute<FrameworkSettingAttribute>())
            {
                allTypes.Add(t);
            }

            foreach (System.Type host in allTypes)
            {
                foreach (System.Reflection.FieldInfo field in host.GetFields(
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic))
                {
                    if (!System.Attribute.IsDefined(field, typeof(SerializeReference)))
                    {
                        continue;
                    }

                    string fieldKey = host.FullName + "." + field.Name;
                    if (!scannedFields.Add(fieldKey))
                    {
                        continue;
                    }

                    System.Type fieldType = field.FieldType;
                    if (fieldType.IsArray)
                    {
                        fieldType = fieldType.GetElementType();
                    }

                    if (fieldType == null)
                    {
                        continue;
                    }

                    foreach (System.Type candidate in UnityEditor.TypeCache.GetTypesDerivedFrom(fieldType))
                    {
                        if (candidate.IsAbstract || candidate.IsInterface ||
                            candidate.ContainsGenericParameters || string.IsNullOrEmpty(candidate.FullName) ||
                            System.Attribute.IsDefined(candidate, typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute)) ||
                            IsTestAssembly(candidate))
                        {
                            continue;
                        }

                        string assemblyName = candidate.Assembly.GetName().Name;
                        if (!string.IsNullOrEmpty(assemblyName))
                        {
                            assemblies.Add(assemblyName);
                        }
                    }
                }
            }

            return new System.Collections.Generic.List<string>(assemblies);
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
