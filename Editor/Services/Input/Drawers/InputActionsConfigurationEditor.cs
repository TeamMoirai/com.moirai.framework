using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Sirenix.OdinInspector.Editor;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// <see cref="InputActionsConfiguration"/> 的自定义检视器：驱动模板代码生成并落盘强类型动作结构体。
    /// </summary>
    [CustomEditor(typeof(InputActionsConfiguration))]
    public class InputActionsConfigurationEditor : OdinEditor
    {
        private const string TEMPLATE_FILE_NAME = "template-input-actions";
        private InputActionsConfiguration _target;

        /// <inheritdoc />
        protected override void OnEnable()
        {
            base.OnEnable();
            _target = target as InputActionsConfiguration;
        }

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            if (_target == null) return;

            EditorGUILayout.HelpBox(
                $"单击该按钮替换原始的 “{_target.m_ClassName}.cs” 文件。用于需要在不修改代码的情况下创建自定义动作。",
                MessageType.None);

            if (!GUILayout.Button("Generate C# Class")) return;

            bool confirmed = EditorUtility.DisplayDialog(
                "Create Actions",
                "警告： 生成并覆盖 C# 脚本。\n确定要继续吗？", "Yes", "No");
            if (!confirmed) return;

            try
            {
                string templateAssetPath = FindTemplateAssetPath();
                if (string.IsNullOrEmpty(templateAssetPath))
                    throw new InvalidOperationException("未找到输入动作代码生成模板 template-input-actions.txt。");

                string output;
                var templateAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(templateAssetPath);
                if (templateAsset == null)
                    throw new InvalidOperationException($"模板资产读取失败：{templateAssetPath}");

                output = InputActionsCodeGenerator.Generate(templateAsset.text, _target.m_Namespace,
                    _target.m_ClassName, _target.m_ActionsGroup,
                    _target.m_BoolActions, _target.m_FloatActions, _target.m_Vector2Actions);

                string directory = PathUtility.TruncatePath(AssetDatabase.GetAssetPath(_target), 1);
                string cSharpScriptPath = directory + "/" + _target.m_ClassName + ".cs";
                File.WriteAllText(cSharpScriptPath, output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                AssetDatabase.Refresh();
                Debug.Log($"Generated input actions script: {cSharpScriptPath}");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Create Actions Failed", exception.Message, "OK");
            }
        }

        /// <summary>
        /// 定位包内权威模板资产路径（优先相对本编辑器脚本所在目录推导，兼容 embedded 与 PackageCache 安装形态）。
        /// </summary>
        /// <returns>模板资产的 AssetDatabase 路径，未找到返回 null。</returns>
        internal static string FindTemplateAssetPath()
        {
            string[] scriptGuids = AssetDatabase.FindAssets($"{nameof(InputActionsConfigurationEditor)} t:MonoScript");
            for (int i = 0; i < scriptGuids.Length; i++)
            {
                string scriptPath = AssetDatabase.GUIDToAssetPath(scriptGuids[i]);
                if (!scriptPath.EndsWith("InputActionsConfigurationEditor.cs", StringComparison.Ordinal)) continue;

                string drawersDir = Path.GetDirectoryName(scriptPath);
                string inputEditorDir = string.IsNullOrEmpty(drawersDir) ? null : Path.GetDirectoryName(drawersDir);
                if (string.IsNullOrEmpty(inputEditorDir)) continue;

                string candidate = inputEditorDir.Replace('\\', '/') + "/" + TEMPLATE_FILE_NAME + ".txt";
                if (AssetDatabase.LoadAssetAtPath<TextAsset>(candidate) != null) return candidate;
            }

            string[] templateGuids = AssetDatabase.FindAssets($"{TEMPLATE_FILE_NAME} t:TextAsset");
            for (int i = 0; i < templateGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(templateGuids[i]);
                if (path.EndsWith("/" + TEMPLATE_FILE_NAME + ".txt", StringComparison.Ordinal)) return path;
            }

            return null;
        }
    }
}
