using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Moirai.Atropos.UI.UGUI;
using Moirai.Atropos.UI.UGUI.Binding;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.SceneManagement;
using UnityEngine;

using UIBindData = Moirai.Atropos.UI.UGUI.Binding.UIBindData;

namespace Moirai.Atropos.UI.Editor.UIGenerator
{
    /// <summary>
    /// 一键生成/刷新菜单：生成 Binder 序列化字段、绑定特性与适配器初始化，脚本重载后回写 Prefab 引用。
    /// </summary>
    public static class UIBindingGeneratorMenu
    {
        private const string TYPE_NAME_KEY = "Moirai.Atropos.UI.Binding.Generate.TypeName";
        private const string INSTANCE_ID_KEY = "Moirai.Atropos.UI.Binding.Generate.InstanceId";
        private const string ASSET_PATH_KEY = "Moirai.Atropos.UI.Binding.Generate.AssetPath";
        private const string HIERARCHY_PATH_KEY = "Moirai.Atropos.UI.Binding.Generate.HierarchyPath";

        /// <summary>
        /// 菜单入口 GameObject/UI Binding/Generate or Refresh。
        /// </summary>
        [MenuItem("GameObject/UI Binding/Generate or Refresh", false, 2000)]
        public static void GenerateOrRefresh()
        {
            var root = Selection.activeGameObject;
            if (root == null)
            {
                Debug.LogWarning("UIBINDGENMENU: 请先选中 Prefab 或场景中的视图根节点。");
                return;
            }

            try
            {
                var assetPath = GetAssetPath(root);
                if (string.IsNullOrEmpty(assetPath))
                {
                    Debug.LogWarning(
                        "UIBINDGENMENU: 未能定位当前节点的预制体资产路径（Prefab 模式请在内容根下选中，场景实例请选中预制体实例根）；已拒绝生成。");
                    return;
                }

                var generation = UIGeneratorSettingsAdapter.Resolve(assetPath);
                if (string.IsNullOrEmpty(generation.OutputDirectory))
                {
                    Debug.LogWarning(
                        $"UIBINDGENMENU: '{assetPath}' 未命中 UIScriptGenerateConfigs 的 UIPrefabRootPath，已拒绝生成；当前配置根目录：{DescribePrefabRoots()}。");
                    return;
                }

                var pathErrors = UIBindingValidator.ValidateOutputDirectory(generation.OutputDirectory);
                if (pathErrors.Count > 0)
                {
                    Debug.LogWarning("UIBINDGENMENU: " + string.Join(Environment.NewLine, pathErrors));
                    return;
                }

                var outputDirectory = generation.OutputDirectory;
                var viewName = UIBindGeneratorSettings.IdentifierFormatter != null
                    ? UIBindGeneratorSettings.IdentifierFormatter.GetClassName(root)
                    : SanitizeTypeName(root.name);
                var binderName = viewName + "Binder";
                Directory.CreateDirectory(outputDirectory);
                var outputPath = Path.Combine(outputDirectory, binderName + ".g.cs").Replace('\\', '/');

                File.WriteAllText(outputPath, Emit(root, viewName, generation), new UTF8Encoding(false));
                RememberGenerationContext(root, assetPath, binderName);
                AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceUpdate);
                if (FindBinderType(binderName) != null && TryBind(root, binderName))
                {
                    CleanupGenerationContext();
                }

                Debug.Log($"UIBINDGENMENU: 已生成 {outputPath}；编译完成后自动挂载并回写引用。");
            }
            catch (Exception exception)
            {
                CleanupGenerationContext();
                Debug.LogException(exception);
            }
        }

        /// <summary>
        /// 生成 Binder partial 源（默认生成上下文）；用户 partial 文件不会被覆盖。
        /// </summary>
        /// <param name="root">视图根节点。</param>
        /// <param name="viewName">视图类型名。</param>
        /// <returns>生成源文本。</returns>
        public static string Emit(GameObject root, string viewName)
        {
            return Emit(root, viewName, UIGeneratorSettingsAdapter.Resolve(GetAssetPath(root)));
        }

        /// <summary>
        /// 生成 Binder partial 源；按 <see cref="UIGenerationContext"/> 落命名空间与资源档标记。
        /// </summary>
        /// <param name="root">视图根节点。</param>
        /// <param name="viewName">视图类型名。</param>
        /// <param name="generation">生成上下文。</param>
        /// <returns>生成源文本。</returns>
        public static string Emit(GameObject root, string viewName, UIGenerationContext generation)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            if (string.IsNullOrWhiteSpace(viewName))
            {
                throw new ArgumentException("视图类型名不得为空。", nameof(viewName));
            }

            if (string.IsNullOrEmpty(generation.OutputDirectory))
            {
                throw new InvalidOperationException(
                    "UIBINDGENMENU: 未命中 UIScriptGenerateConfigs 的 UIPrefabRootPath；请先配置 Prefab 根目录与输出目录。");
            }

            var classErrors = UIBindingValidator.ValidateClassName(viewName);
            if (classErrors.Count > 0)
            {
                throw new InvalidOperationException(string.Join(Environment.NewLine, classErrors));
            }

            var outputErrors = UIBindingValidator.ValidateOutputDirectory(generation.OutputDirectory);
            if (outputErrors.Count > 0)
            {
                throw new InvalidOperationException(string.Join(Environment.NewLine, outputErrors));
            }

            var data = CollectBindingData(root);
            if (data.Count == 0)
            {
                throw new InvalidOperationException("UIBINDGENMENU: 当前层级没有可绑定控件。");
            }

            var errors = new UIBindingValidator().Validate(data);
            if (errors.Count > 0)
            {
                throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
            }

            var options = new UIBinderEmitOptions
            {
                Namespace = generation.Namespace,
                IncludeDisallowMultipleComponent = true,
                AdapterTypes = UIBinderAdapterCatalog.Resolve(),
                AttributeLineResolver = (binderName, entry) =>
                {
                    var binding = ResolveBindingOverride(binderName, entry);
                    return string.IsNullOrEmpty(binding.Kind)
                        ? null
                        : $"[{binding.Kind}({binding.FormatArguments()})]";
                },
            };

            var unmapped = new HashSet<string>(StringComparer.Ordinal);
            var text = UIBinderEmitter.Emit(data, viewName, options, unmapped);
            foreach (var typeName in unmapped)
            {
                Debug.LogWarning($"UIBINDGEN: 组件类型 '{typeName}' 未配置适配器，契约成员留空；可在 UIBindGeneratorSettings 追加映射。");
            }

            return text;
        }

        /// <summary>
        /// 挂载 Binder 并按收集结果回写序列化引用；重复调用保持幂等。
        /// </summary>
        /// <param name="root">视图根节点。</param>
        /// <param name="binderTypeName">Binder 类型名或 FullName。</param>
        /// <returns>挂载与回写成功为真。</returns>
        public static bool TryBind(GameObject root, string binderTypeName)
        {
            if (root == null || string.IsNullOrWhiteSpace(binderTypeName))
            {
                return false;
            }

            var binderType = FindBinderType(binderTypeName);
            if (binderType == null || !typeof(UIBindComponent).IsAssignableFrom(binderType))
            {
                Debug.LogError($"UIBINDGENMENU: 找不到 Binder 类型 '{binderTypeName}'。");
                return false;
            }

            var binder = root.GetComponent(binderType);
            if (binder == null)
            {
                binder = root.AddComponent(binderType);
            }
            var data = CollectBindingData(root);
            var serialized = new SerializedObject(binder);
            foreach (var entry in data)
            {
                var property = serialized.FindProperty("m_" + entry.FieldName);
                if (property == null)
                {
                    Debug.LogError($"UIBINDGENMENU: {binderType.Name} 缺少序列化字段 'm_{entry.FieldName}'。");
                    return false;
                }

                if (!entry.IsArray)
                {
                    property.objectReferenceValue = entry.SourceComponent;
                    continue;
                }

                property.arraySize = entry.Sources.Length;
                for (var i = 0; i < entry.Sources.Length; i++)
                {
                    property.GetArrayElementAtIndex(i).objectReferenceValue = entry.Sources[i];
                }
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (PrefabUtility.IsPartOfPrefabInstance(binder))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(binder);
            }

            EditorUtility.SetDirty(binder);
            EditorUtility.SetDirty(root);
            return true;
        }

        [DidReloadScripts]
        private static void BindUIScript()
        {
            if (!EditorPrefs.HasKey(TYPE_NAME_KEY))
            {
                return;
            }

            try
            {
                var root = ResolveGenerationTarget();
                if (root != null)
                {
                    TryBind(root, EditorPrefs.GetString(TYPE_NAME_KEY, string.Empty));
                }
            }
            finally
            {
                CleanupGenerationContext();
            }
        }

        /// <summary>声明式绑定成员名覆盖表：Binder 类型名 → 字段名 → 绑定特性描述。</summary>
        /// <remarks>仅列入的条目生成 [Bind]/[Command] 特性；其余契约成员供窗口手写绑定（每后端绑定方式按设计而定，不强行统一）。
        /// </remarks>
        private static readonly Dictionary<string, Dictionary<string, BindingOverride>>
            s_BindingNameOverrides = new(StringComparer.Ordinal)
            {
                ["ConfirmDialogBinder"] = new(StringComparer.Ordinal)
                {
                    ["LabelTitle"] = new BindingOverride("Bind", "Title"),
                    ["LabelDesc"] = new BindingOverride("Bind", "Description"),
                    ["SuperBtnSubmit"] = new BindingOverride("Command", "SubmitCommand"),
                    ["SuperBtnCancel"] = new BindingOverride("Command", "CancelCommand"),
                },
                ["QuantitySelectorBinder"] = new(StringComparer.Ordinal)
                {
                    ["TmpItemName"] = new BindingOverride("Bind", "Prompt"),
                    ["TmpCountInfo"] = new BindingOverride("Bind", "CountText"),
                    ["SuperBtnSubmit"] = new BindingOverride("Command", "ConfirmCommand"),
                    ["SuperBtnClose"] = new BindingOverride("Command", "CancelCommand"),
                },
                ["RenameWindowBinder"] = new(StringComparer.Ordinal)
                {
                    ["TmpInputName"] = new BindingOverride("Bind", "DraftName", "TwoWay"),
                    ["SuperBtnSubmit"] = new BindingOverride("Command", "ConfirmCommand"),
                    ["SuperBtnClose"] = new BindingOverride("Command", "CancelCommand"),
                },
            };

        /// <summary>
        /// 声明式绑定特性描述：特性种类、ViewModel 成员名与可选模式/转换器。
        /// </summary>
        private readonly struct BindingOverride
        {
            /// <summary>特性种类（Bind/Command）。</summary>
            public readonly string Kind;

            /// <summary>ViewModel 成员名。</summary>
            public readonly string Member;

            /// <summary>绑定模式；为空走默认。</summary>
            public readonly string Mode;

            /// <summary>值转换器类型全名；为空不发射。</summary>
            public readonly string ConverterType;

            /// <summary>
            /// 构造绑定特性描述。
            /// </summary>
            /// <param name="kind">特性种类。</param>
            /// <param name="member">ViewModel 成员名。</param>
            /// <param name="mode">绑定模式。</param>
            /// <param name="converterType">值转换器类型全名。</param>
            public BindingOverride(string kind, string member, string mode = null,
                string converterType = null)
            {
                Kind = kind;
                Member = member;
                Mode = mode;
                ConverterType = converterType;
            }

            /// <summary>
            /// 发射特性参数串（不含特性名与括号）。
            /// </summary>
            /// <returns>参数串。</returns>
            public string FormatArguments()
            {
                var arguments = "\"" + Member + "\"";
                if (!string.IsNullOrEmpty(Mode))
                {
                    arguments += ", BindingMode." + Mode;
                }

                if (!string.IsNullOrEmpty(ConverterType))
                {
                    arguments += ", ConverterType = typeof(" + ConverterType + ")";
                }

                return arguments;
            }
        }

        /// <summary>
        /// 解析条目的声明式绑定覆盖；未列入返回空描述。
        /// </summary>
        /// <param name="binderName">Binder 类型名。</param>
        /// <param name="entry">绑定数据。</param>
        /// <returns>绑定特性描述。</returns>
        private static BindingOverride ResolveBindingOverride(string binderName,
            UIBindData entry)
        {
            if (s_BindingNameOverrides.TryGetValue(binderName, out var map)
                && map.TryGetValue(entry.FieldName, out var binding))
            {
                return binding;
            }

            return default;
        }


        /// <summary>
        /// 按生成设置收集绑定数据：元素前缀、分隔符、排除词与数组规则均来自配置。
        /// </summary>
        /// <param name="root">视图根节点。</param>
        /// <returns>合并后的绑定数据。</returns>
        private static List<UIBindData> CollectBindingData(GameObject root)
        {
            UIViewBindCollector.Reset();
            return UIViewBindCollector.Collect(root);
        }

        private static void RememberGenerationContext(GameObject root, string assetPath, string binderName)
        {
            var generationRoot = GetGenerationRootTransform(root);
            EditorPrefs.SetString(TYPE_NAME_KEY, binderName);
#if UNITY_6000_5_OR_NEWER
            // EditorPrefs 没有 ulong 存取口，实体 ID 以十进制字符串暂存，读取时用 EntityId.FromULong 还原
            EditorPrefs.SetString(INSTANCE_ID_KEY, EntityId.ToULong(root.GetEntityId()).ToString());
#else
            EditorPrefs.SetInt(INSTANCE_ID_KEY, root.GetInstanceID());
#endif
            EditorPrefs.SetString(ASSET_PATH_KEY, assetPath ?? string.Empty);
            EditorPrefs.SetString(HIERARCHY_PATH_KEY, GetHierarchyPath(root.transform, generationRoot));
        }

        private static GameObject ResolveGenerationTarget()
        {
#if UNITY_6000_5_OR_NEWER
            var instance = ulong.TryParse(EditorPrefs.GetString(INSTANCE_ID_KEY, string.Empty), out var storedEntityId)
                ? EditorUtility.EntityIdToObject(EntityId.FromULong(storedEntityId))
                : null;
#else
#pragma warning disable CS0618 // InstanceID→EntityId 迁移未做，暂留旧桥接
            var instance = EditorUtility.InstanceIDToObject(EditorPrefs.GetInt(INSTANCE_ID_KEY, -1));
#pragma warning restore CS0618
#endif
            if (instance != null)
            {
                return instance as GameObject;
            }

            var assetPath = EditorPrefs.GetString(ASSET_PATH_KEY, string.Empty);
            if (string.IsNullOrEmpty(assetPath))
            {
                return null;
            }

            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && string.Equals(stage.assetPath, assetPath, StringComparison.OrdinalIgnoreCase))
            {
                return ResolveTargetByHierarchyPath(stage.prefabContentsRoot?.transform)?.gameObject
                       ?? stage.prefabContentsRoot;
            }

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            return asset != null
                ? ResolveTargetByHierarchyPath(asset.transform)?.gameObject ?? asset
                : null;
        }

        private static Transform GetGenerationRootTransform(GameObject root)
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.IsPartOfPrefabContents(root))
            {
                return stage.prefabContentsRoot?.transform;
            }

            var prefabRoot = PrefabUtility.GetNearestPrefabInstanceRoot(root);
            return prefabRoot != null ? prefabRoot.transform : root.transform.root;
        }

        private static string GetHierarchyPath(Transform target, Transform root)
        {
            if (target == null || root == null)
            {
                return string.Empty;
            }

            var parts = new System.Collections.Generic.List<int>();
            var current = target;
            while (current != null && current != root)
            {
                parts.Add(current.GetSiblingIndex());
                current = current.parent;
            }

            if (current != root)
            {
                return string.Empty;
            }

            parts.Reverse();
            return string.Join("/", parts);
        }

        private static Transform ResolveTargetByHierarchyPath(Transform root)
        {
            if (root == null)
            {
                return null;
            }

            var path = EditorPrefs.GetString(HIERARCHY_PATH_KEY, string.Empty);
            if (string.IsNullOrEmpty(path))
            {
                return root;
            }

            var current = root;
            foreach (var part in path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!int.TryParse(part, out var index) || index < 0 || index >= current.childCount)
                {
                    return null;
                }

                current = current.GetChild(index);
            }

            return current;
        }

        /// <summary>
        /// 按类型名查找 Binder 类型：FullName 精确匹配优先；其次取首个简单名命中。
        /// </summary>
        /// <param name="typeName">Binder 类型名或 FullName。</param>
        /// <returns>匹配的 Binder 类型；找不到或无候选为 null。</returns>
        private static Type FindBinderType(string typeName)
        {
            Type simpleNameMatch = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic || assembly.GetName().Name == "UnityEditor"
                    || assembly.GetName().Name.EndsWith(".Editor", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (var type in GetLoadableTypes(assembly))
                {
                    if (type == null || !type.IsClass || type.IsAbstract)
                    {
                        continue;
                    }

                    if (type.FullName == typeName)
                    {
                        return type;
                    }

                    if (type.Name == typeName && simpleNameMatch == null)
                    {
                        simpleNameMatch = type;
                    }
                }
            }

            return simpleNameMatch;
        }

        private static Type[] GetLoadableTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                return exception.Types.Where(type => type != null).ToArray();
            }
        }

        /// <summary>
        /// 定位节点所属的预制体资产路径：Prefab 模式取阶段资产、资产本体直取、场景实例回退源资产。
        /// </summary>
        /// <param name="root">视图根节点。</param>
        /// <returns>Assets 相对路径；无法定位返回空串。</returns>
        internal static string GetAssetPath(GameObject root)
        {
            // Prefab 模式的内容根不在资产数据库里：GetAssetPath 为空、也没有可映射的源对象，改取当前阶段的资产路径。
            var prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefabStage != null && prefabStage.IsPartOfPrefabContents(root))
            {
                return prefabStage.assetPath;
            }

            // prefab 资产本体走 GetAssetPath 直取；场景实例回退到对应源资产。
            var path = AssetDatabase.GetAssetPath(root);
            if (!string.IsNullOrEmpty(path))
            {
                return path;
            }

            var prefab = PrefabUtility.GetCorrespondingObjectFromSource(root);
            return prefab != null ? AssetDatabase.GetAssetPath(prefab) : string.Empty;
        }

        /// <summary>
        /// 拼接已配置的 UI 预制体根目录，供未命中时提示对照。
        /// </summary>
        /// <returns>逗号分隔的根目录列表；未配置返回“（无）”。</returns>
        private static string DescribePrefabRoots()
        {
            var roots = UIBindGeneratorSettings.UIScriptGenerateConfigs
                .Where(config => config != null && !string.IsNullOrEmpty(config.UIPrefabRootPath))
                .Select(config => config.UIPrefabRootPath.TrimEnd('/'))
                .Distinct()
                .ToArray();
            return roots.Length == 0 ? "（无）" : string.Join(", ", roots);
        }

        private static void CleanupGenerationContext()
        {
            EditorPrefs.DeleteKey(TYPE_NAME_KEY);
            EditorPrefs.DeleteKey(INSTANCE_ID_KEY);
            EditorPrefs.DeleteKey(ASSET_PATH_KEY);
            EditorPrefs.DeleteKey(HIERARCHY_PATH_KEY);
        }

        private static string SanitizeTypeName(string raw)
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
    }
}
