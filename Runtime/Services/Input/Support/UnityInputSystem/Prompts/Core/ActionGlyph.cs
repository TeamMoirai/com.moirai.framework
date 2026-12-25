#if ENABLE_INPUT_SYSTEM
using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Moirai.Atropos.Input.Prompts
{
    /// <summary>
    /// 动作的完整路径和对应图标。
    /// </summary>
    [Serializable]
    public class ActionGlyph : PromptGlyph
    {
        [Tooltip("动作绑定的完整路径，例如 \"<Gamepad>/leftStick\"")]
        [VerticalGroup(BINDING_GROUP), LabelText("Binding Path")]
        [SerializeField] private string m_ActionBindingPath;

        /// <summary>动作绑定的完整路径，例如 <![CDATA["<Gamepad>/leftStick"]]>。</summary>
        /// <remarks>详情可见 https://docs.unity3d.com/Packages/com.unity.inputsystem@1.5/manual/ActionBindings.html</remarks>
        public string ActionBindingPath => m_ActionBindingPath;
    }
}
#endif
