#if ENABLE_INPUT_SYSTEM
using System;
using System.Collections.Generic;
using Moirai.Atropos.Attributes;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Moirai.Atropos.Input.Prompts
{
    /// <summary>
    /// 单个输入设备（如 PlayStation 4 Controller）的字形提示映射资产。
    /// </summary>
    [CreateAssetMenu(menuName = "Moirai/Input/Glyph Map", order = 1)]
    public class GlyphMap : ScriptableObject
    {
        [Tooltip("此资产支持的设备类型（可以是多个，例如 mouse/keyboard）")]
        [SerializeField] private DeviceGlyph[] m_DeviceGlyphs;

        /// <summary>此资产支持的设备类型（可以是多个，例如 mouse/keyboard）。</summary>
        public DeviceGlyph[] DeviceGlyphs => m_DeviceGlyphs;

        [Tooltip("设备描述")]
        [TextAreaResizable]
        [SerializeField] private string m_DeviceDescription;

        /// <summary>设备描述。</summary>
        public string DeviceDescription => m_DeviceDescription;

        [Tooltip("所有动作绑定及其相应提示图标的列表")]
        [TableList(ShowPaging = true)]
        [SerializeField] private ActionGlyph[] m_ActionGlyphs;

        /// <summary>所有动作绑定及其相应提示图标的列表。</summary>
        public ActionGlyph[] ActionGlyphs => m_ActionGlyphs;

        [NonSerialized] private string[] _deviceNames;

        /// <summary>可用于标识此设备的设备名称（去除首尾空白、忽略空项并按首次出现顺序去重）。</summary>
        public string[] DeviceNames => _deviceNames ??= BuildDeviceNames();

        private void OnValidate()
        {
            _deviceNames = null;
        }

        private string[] BuildDeviceNames()
        {
            if (m_DeviceGlyphs == null || m_DeviceGlyphs.Length == 0) return Array.Empty<string>();

            var names = new List<string>(m_DeviceGlyphs.Length);
            for (int i = 0; i < m_DeviceGlyphs.Length; i++)
            {
                string deviceName = m_DeviceGlyphs[i]?.DeviceName;
                if (string.IsNullOrWhiteSpace(deviceName)) continue;

                string trimmed = deviceName.Trim();
                if (!names.Contains(trimmed)) names.Add(trimmed);
            }

            return names.Count == 0 ? Array.Empty<string>() : names.ToArray();
        }
    }
}
#endif
