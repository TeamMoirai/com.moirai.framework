using System;
using System.Collections.Generic;
using Moirai.Atropos.UI.Editor.UIGenerator;

namespace Moirai.Atropos.UI.Editor.UIGenerator
{
    /// <summary>
    /// 适配器映射解析：框架内置 + 宿主在生成设置里追加的控件适配器。
    /// </summary>
    /// <remarks>读取设置失败（未建资产/编辑器早期阶段）时退回框架内置映射，不影响生成可用性。</remarks>
    public static class UIBinderAdapterCatalog
    {
        /// <summary>
        /// 解析当前生效的组件类型 → 适配器类型全名映射。
        /// </summary>
        /// <returns>合并后的只读映射。</returns>
        public static IReadOnlyDictionary<string, string> Resolve()
        {
            var map = new Dictionary<string, string>(UIBinderEmitOptions.DefaultAdapterTypes, StringComparer.Ordinal);
            List<UIBinderAdapterMapping> custom;
            try
            {
                custom = UIBindGeneratorSettings.BinderAdapterMappings;
            }
            catch (Exception)
            {
                return map;
            }

            if (custom == null)
            {
                return map;
            }

            for (var i = 0; i < custom.Count; i++)
            {
                var entry = custom[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.ComponentTypeName)
                    || string.IsNullOrWhiteSpace(entry.AdapterTypeFullName))
                {
                    continue;
                }

                map[entry.ComponentTypeName.Trim()] = entry.AdapterTypeFullName.Trim();
            }

            return map;
        }
    }
}
