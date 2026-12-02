using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.UI.FairyGUI.Editor
{
    /// <summary>
    /// FairyGUI 安装校验器：安装/启用后端包前给出明确错误与安装指引。
    /// </summary>
    public static class FairyGUIInstallationValidator
    {
        /// <summary>
        /// 校验 FairyGUI 官方运行库是否已安装；缺失时打印错误并返回失败。
        /// </summary>
        /// <returns>运行库已安装为真。</returns>
        [MenuItem("Assets/UI Binding/FairyGUI/Validate Installation", false, 2100)]
        public static bool Validate()
        {
            var available = false;
            foreach (var assembly in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                if (string.Equals(assembly.GetName().Name, "FairyGUI", System.StringComparison.Ordinal))
                {
                    available = true;
                    break;
                }
            }

            if (!available)
            {
                Debug.LogError(
                    "FAIRYGUI: 未检测到 FairyGUI 官方运行库。" +
                    "请从官方渠道（fairygui.com）下载 Unity Runtime 并导入工程；" +
                    "本包不捆绑运行库或编辑器，许可由使用方自行遵守。");
            }

            return available;
        }
    }
}
