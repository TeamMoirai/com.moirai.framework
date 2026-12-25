#if ENABLE_INPUT_SYSTEM
using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Moirai.Atropos.Input.Prompts
{
    /// <summary>
    /// 图标与 TMP Sheet 绑定。
    /// </summary>
    [Serializable]
    public class PromptGlyph
    {
        /// <summary>Odin 布局分组键。</summary>
        internal const string BINDING_GROUP = "Binding";

        [TableColumnWidth(57, Resizable = false)]
        [PreviewField(Alignment = ObjectFieldAlignment.Left)]
        [SerializeField] private Sprite m_Icon;

        /// <summary>对应的图标。假设 TMP Sprite 资源和 Sprite 已同步并且有相同的名称。</summary>
        public Sprite Icon => m_Icon;

        [VerticalGroup(BINDING_GROUP), LabelText("Sprite Sheet Name")]
        [ReadOnly]
        [SerializeField] private string m_TextMeshSpriteSheetName;

        /// <summary>包含此字形的 text mesh sprite sheet 的名称。</summary>
        public string TextMeshSpriteSheetName { get => m_TextMeshSpriteSheetName; internal set => m_TextMeshSpriteSheetName = value; }
    }
}
#endif
