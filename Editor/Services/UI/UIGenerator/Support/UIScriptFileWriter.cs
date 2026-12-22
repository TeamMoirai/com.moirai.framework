using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

using Moirai.Atropos.UI.Editor.UIGenerator;

namespace Moirai.Atropos.UI.Editor.UIGenerator
{
    /// <summary>
    /// 脚本文件写入器。
    /// </summary>
    public interface IUIScriptFileWriter
    {
        void Write(GameObject targetObject, string className, string scriptContent, UIScriptGenerateData scriptGenerateData, string windowScriptContent);
    }

    /// <summary>
    /// 默认脚本文件写入器实现。
    /// </summary>
    [Serializable]
    [ProviderDisplay(title: "默认脚本写入器", description: "在生成目录写出 .g.cs 与窗口脚本，内容未变时跳过并刷新资产")]
    [MovedFrom(true, "Moirai.Atropos.UGUIGenerator", null, "DefaultUIScriptFileWriter")]
    public sealed class DefaultUIScriptFileWriter : IUIScriptFileWriter
    {
        /// <inheritdoc/>
        public void Write(GameObject targetObject, string className, string scriptContent, UIScriptGenerateData scriptGenerateData, string windowScriptContent)
        {
            if (string.IsNullOrEmpty(className)) throw new ArgumentNullException(nameof(className));
            if (scriptContent == null) throw new ArgumentNullException(nameof(scriptContent));
            if (scriptGenerateData == null) throw new ArgumentNullException(nameof(scriptGenerateData));
            if (windowScriptContent == null) throw new ArgumentNullException(nameof(windowScriptContent));

            var scriptFolderPath = scriptGenerateData.GenerateHolderCodePath;
            var scriptFilePath = Path.Combine(scriptFolderPath, $"{className}.g.cs");

            Directory.CreateDirectory(scriptFolderPath);

            #region 自动生成脚本 [AUTO GEN SCRIPT]

            scriptContent = scriptContent.TrimStart(Environment.NewLine.ToCharArray()).TrimEnd(Environment.NewLine.ToCharArray());

            if (File.Exists(scriptFilePath) && IsContentUnchanged(scriptFilePath, scriptContent))
            {
                return;
            }

            File.WriteAllText(scriptFilePath, scriptContent, new UTF8Encoding(false));

            #endregion

            #region 窗口实现类模板 [WINDOW IMPL TEMPLATE]

            windowScriptContent = windowScriptContent.TrimEnd(Environment.NewLine.ToCharArray());

            var windowFilePath = Path.Combine(scriptFolderPath, $"{className}.cs");

            if (!File.Exists(windowFilePath) || !IsContentUnchanged(windowFilePath, windowScriptContent))
            {
                File.WriteAllText(windowFilePath, windowScriptContent, new UTF8Encoding(false));
            }

            #endregion

            AssetDatabase.Refresh();
        }

        private static bool IsContentUnchanged(string filePath, string newContent)
        {
            var existingContent = File.ReadAllText(filePath, Encoding.UTF8);
            return string.Equals(existingContent, newContent);
        }
    }
}