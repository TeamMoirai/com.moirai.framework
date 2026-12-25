using System.Runtime.CompilerServices;
using UnityEngine;

namespace Moirai.Atropos.Input
{
    /// <summary>
    /// 可序列化的浮点输入动作值封装。
    /// </summary>
    [System.Serializable]
    public struct FloatAction
    {
        [SerializeField] private float m_Value;

        /// <summary>动作的当前值。</summary>
        public float Value
        {
            get => m_Value;
            set => m_Value = value;
        }

        /// <summary>
        /// 重置该动作的值。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Reset()
        {
            m_Value = 0f;
        }
    }

#if UNITY_EDITOR
    /// <summary>
    /// <see cref="FloatAction"/> 的 Inspector 属性绘制器。
    /// </summary>
    [UnityEditor.CustomPropertyDrawer(typeof(FloatAction))]
    public class FloatActionEditor : ActionPropertyDrawer { }
#endif
}
