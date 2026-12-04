using System;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 一次性编辑器资产迁移：把 SaveServiceSettings 上旧的类型名字符串转为 <c>[SerializeReference]</c> 直选实例。
    /// </summary>
    /// <remarks>
    /// 项目尚未发布，运行时不保留"旧全名 → 实例"映射；所有配置资产都在仓内，编辑器迁移即可覆盖。 <br />
    /// 迁移逐资产进行，解析失败时报出资产路径与旧全名并跳过，不猜测替代实现。 <br />
    /// 迁移成功后清空旧字段，下次加载不再重复处理。
    /// </remarks>
    internal static class SaveDefaultSerializerMigration
    {
        private const string LEGACY_FIELD = "m_DefaultSerializerTypeName";
        private const string REFERENCE_FIELD = "m_DefaultSerializer";

        [InitializeOnLoadMethod]
        private static void MigrateOnLoad()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:SaveServiceSettings"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                SaveServiceSettings settings = AssetDatabase.LoadAssetAtPath<SaveServiceSettings>(path);
                if (settings == null)
                {
                    continue;
                }

                SerializedObject serialized = new SerializedObject(settings);
                SerializedProperty legacy = serialized.FindProperty(LEGACY_FIELD);
                if (legacy == null || string.IsNullOrWhiteSpace(legacy.stringValue))
                {
                    continue;
                }

                string typeName = legacy.stringValue;
                Type type = AssemblyUtility.GetType(typeName);
                if (type == null || type.IsAbstract || !typeof(ISaveSerializer).IsAssignableFrom(type))
                {
                    Debug.LogError($"[SaveService] Migration failed for '{path}': old serializer type '{typeName}' " +
                                   "cannot be resolved to a concrete ISaveSerializer. Fix the asset manually.");
                    continue;
                }

                SerializedProperty reference = serialized.FindProperty(REFERENCE_FIELD);
                if (reference == null)
                {
                    Debug.LogError($"[SaveService] Migration failed for '{path}': field '{REFERENCE_FIELD}' is missing.");
                    continue;
                }

                reference.managedReferenceValue = Activator.CreateInstance(type);
                legacy.stringValue = string.Empty;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
                Debug.Log($"[SaveService] Migrated default serializer on '{path}' from '{typeName}' to direct reference.");
            }
        }
    }
}
