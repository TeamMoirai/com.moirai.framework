#if UNITY_EDITOR
using UnityEngine;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 输入动作属性绘制器基类：查找 <c>m_Value</c> 属性、按标准标签宽度绘制标签与值字段（<see cref="BoolAction"/>、<see cref="FloatAction"/>、
    /// <see cref="Vector2Action"/> 共用）。
    /// </summary>
    public abstract class ActionPropertyDrawer : UnityEditor.PropertyDrawer
    {
        /// <summary>
        /// 绘制动作值字段。
        /// </summary>
        /// <param name="position">绘制区域。</param>
        /// <param name="property">序列化属性。</param>
        /// <param name="label">属性标签。</param>
        public override void OnGUI(Rect position, UnityEditor.SerializedProperty property, GUIContent label)
        {
            float originalLabelWidth = UnityEditor.EditorGUIUtility.labelWidth;
            UnityEditor.EditorGUI.BeginProperty(position, label, property);
            try
            {
                UnityEditor.SerializedProperty value = property?.FindPropertyRelative("m_Value");
                Rect labelRect = position;
                labelRect.height = UnityEditor.EditorGUIUtility.singleLineHeight;
                Rect fieldRect = UnityEditor.EditorGUI.PrefixLabel(labelRect, label ?? GUIContent.none);

                if (value != null)
                    UnityEditor.EditorGUI.PropertyField(fieldRect, value, GUIContent.none);
                else
                    UnityEditor.EditorGUI.LabelField(fieldRect, GUIContent.none);
            }
            finally
            {
                UnityEditor.EditorGUIUtility.labelWidth = originalLabelWidth;
                UnityEditor.EditorGUI.EndProperty();
            }
        }
    }
}
#endif
