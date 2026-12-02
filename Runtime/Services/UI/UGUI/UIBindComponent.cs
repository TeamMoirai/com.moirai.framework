using UnityEngine;

namespace Moirai.Atropos.UI.UGUI
{
    /// <summary>
    /// Window/Widget 组件绑定基类：生成 Binder 的统一挂载点。
    /// </summary>
    /// <remarks>序列化引用与事件接线由绑定子项目的一键生成工作流填充；本基类只承载宿主契约。</remarks>
    [DisallowMultipleComponent]
    public abstract class UIBindComponent : MonoBehaviour
    {
#if UNITY_EDITOR
        [HideInInspector]
        [SerializeField] private Vector3 m_Scale;

        /// <remarks>fix: Apply Override 操作时会将 Scale 重置为 (0,0,0)，OnValidate 里恢复。</remarks>
        protected virtual void OnValidate()
        {
            if (transform.localScale == Vector3.zero)
            {
                transform.localScale = m_Scale;
            }
            else
            {
                m_Scale = transform.localScale;
            }
        }
#endif
    }
}
