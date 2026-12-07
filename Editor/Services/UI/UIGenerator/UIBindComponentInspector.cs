using Moirai.Atropos.UI.Editor.UIGenerator;
using Moirai.Atropos.UI.UGUI;
using UnityEditor;
using UnityEngine;

using Moirai.Atropos.UI.Editor.UIGenerator;

namespace Moirai.Atropos.UI.Editor.UIGenerator
{
    /// <summary>
    /// 生成 Binder 的快捷检视面板：一键生成/刷新当前选中视图的绑定代码。
    /// </summary>
    [CustomEditor(typeof(UIBindComponent), true)]
    public sealed class UIBindComponentInspector : UnityEditor.Editor
    {
        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            EditorGUILayout.BeginVertical("HelpBox");
            if (GUILayout.Button("生成/刷新绑定", GUILayout.Height(25)))
            {
                UIBindingGeneratorMenu.GenerateOrRefresh();
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.Space();
            base.OnInspectorGUI();
        }
    }
}
