using System.Collections.Generic;
using System.Text.RegularExpressions;
using Moirai.Atropos.UI.UGUI.Binding;

using UIBindData = Moirai.Atropos.UI.UGUI.Binding.UIBindData;

namespace Moirai.Atropos.UI.Editor.UIGenerator
{
    /// <summary>
    /// 绑定收集结果校验器：视图类名、输出路径、重复字段与空字段检查。
    /// </summary>
    public sealed class UIBindingValidator
    {
        /// <summary>合法 C# 标识符。</summary>
        private static readonly Regex s_IdentifierPattern = new Regex("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

        /// <summary>
        /// 校验视图类名：非空且为合法 C# 标识符。
        /// </summary>
        /// <param name="viewName">视图类型名（不含 Binder 后缀）。</param>
        /// <returns>错误消息列表。</returns>
        public static List<string> ValidateClassName(string viewName)
        {
            var errors = new List<string>(1);
            if (string.IsNullOrWhiteSpace(viewName))
            {
                errors.Add("视图类名为空。");
                return errors;
            }

            if (!s_IdentifierPattern.IsMatch(viewName))
            {
                errors.Add($"视图类名 '{viewName}' 不是合法的 C# 标识符。");
            }

            return errors;
        }

        /// <summary>
        /// 校验输出目录：必须为 Assets 下的相对路径。
        /// </summary>
        /// <param name="outputDirectory">输出目录（Assets 相对）。</param>
        /// <returns>错误消息列表。</returns>
        public static List<string> ValidateOutputDirectory(string outputDirectory)
        {
            var errors = new List<string>(1);
            if (string.IsNullOrWhiteSpace(outputDirectory))
            {
                errors.Add("未配置输出目录（UIScriptGenerateConfigs.GenerateHolderCodePath）。");
                return errors;
            }

            var normalized = outputDirectory.Replace('\\', '/');
            if (!normalized.StartsWith("Assets/", System.StringComparison.Ordinal)
                && !string.Equals(normalized, "Assets", System.StringComparison.Ordinal))
            {
                errors.Add($"输出目录 '{outputDirectory}' 不在 Assets 下，无法写入并导入。");
            }

            return errors;
        }

        /// <summary>
        /// 校验收集结果，返回错误列表（空列表即通过）。
        /// </summary>
        /// <param name="data">收集结果。</param>
        /// <returns>错误消息列表。</returns>
        public List<string> Validate(List<UIBindData> data)
        {
            var errors = new List<string>();
            if (data == null)
            {
                return errors;
            }

            var seen = new HashSet<string>();
            foreach (var entry in data)
            {
                if (string.IsNullOrEmpty(entry.FieldName))
                {
                    errors.Add("字段名为空（节点缺少可解析本地名）。");
                    continue;
                }

                if (entry.SerializedType == null)
                {
                    errors.Add($"字段 '{entry.FieldName}' 缺少具体序列化类型。");
                    continue;
                }

                if (entry.SourceObjects == null || entry.SourceObjects.Length == 0)
                {
                    errors.Add($"字段 '{entry.FieldName}' 没有可回绑对象。");
                    continue;
                }

                for (var i = 0; i < entry.SourceObjects.Length; i++)
                {
                    if (entry.SourceObjects[i] == null)
                    {
                        errors.Add($"字段 '{entry.FieldName}' 的第 {i} 个数组元素缺少来源对象。");
                        break;
                    }
                }

                if (!seen.Add(entry.FieldName))
                {
                    errors.Add($"字段 '{entry.FieldName}' 重复生成，请检查节点命名。");
                }
            }

            return errors;
        }
    }
}
