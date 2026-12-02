using System.Collections.Generic;
using Moirai.Atropos.UI.UGUI.Binding;

namespace Moirai.Atropos.UI.Editor.Binding
{
    /// <summary>
    /// 绑定收集结果校验器：重复字段与空字段检查。
    /// </summary>
    public sealed class UIBindingValidator
    {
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

                if (entry.Sources == null || entry.Sources.Length == 0)
                {
                    errors.Add($"字段 '{entry.FieldName}' 没有可回绑组件。");
                    continue;
                }

                for (var i = 0; i < entry.Sources.Length; i++)
                {
                    if (entry.Sources[i] == null)
                    {
                        errors.Add($"字段 '{entry.FieldName}' 的第 {i} 个数组元素缺少组件。");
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
