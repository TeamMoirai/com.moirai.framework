using System;
using System.IO;
using Moirai.Atropos.UI.Editor.UIGenerator;
using UnityEngine;

namespace Moirai.Atropos.UI.Editor.UIGenerator
{
    /// <summary>
    /// 生成设置解析结果：从 <see cref="UIBindGeneratorSettings"/> 映射到生成器所需的最小上下文。
    /// </summary>
    public readonly struct UIGenerationContext
    {
        /// <summary>生成代码所属命名空间；空表示全局命名空间。</summary>
        public readonly string Namespace;

        /// <summary>生成代码输出目录（Assets 相对）；空表示未命中配置，生成会被拒绝。</summary>
        public readonly string OutputDirectory;

        /// <summary>匹配到的项目名；空表示未命中配置。</summary>
        public readonly string ProjectName;

        /// <summary>是否内置资源档。</summary>
        public readonly bool FromResources;

        /// <summary>组件检查分隔符（配置驱动，默认 #）。</summary>
        public readonly string ComponentSplit;

        /// <summary>组件结尾符（配置驱动，默认 @）。</summary>
        public readonly string ComponentEnd;

        /// <summary>数组分隔符（配置驱动，默认 *）。</summary>
        public readonly string ArraySplit;

        /// <summary>是否发射控件契约成员与适配器初始化；关闭时只产结构字段。</summary>
        public readonly bool EmitControlContracts;

        /// <summary>
        /// 创建生成上下文。
        /// </summary>
        public UIGenerationContext(string ns, string outputDirectory, string projectName, bool fromResources,
            string componentSplit, string componentEnd, string arraySplit, bool emitControlContracts = true)
        {
            Namespace = ns;
            OutputDirectory = outputDirectory;
            ProjectName = projectName;
            FromResources = fromResources;
            ComponentSplit = string.IsNullOrEmpty(componentSplit) ? "#" : componentSplit;
            ComponentEnd = string.IsNullOrEmpty(componentEnd) ? "@" : componentEnd;
            ArraySplit = string.IsNullOrEmpty(arraySplit) ? "*" : arraySplit;
            EmitControlContracts = emitControlContracts;
        }

        /// <summary>全局命名空间默认上下文（保持既有生成契约）。</summary>
        public static UIGenerationContext Default => new UIGenerationContext(
            string.Empty, string.Empty, string.Empty, false, "#", "@", "*");
    }

    /// <summary>
    /// 读取 <see cref="UIBindGeneratorSettings"/> 的适配层：设置缺失、字段为空或读取抛错时回退代码默认值，
    /// 绝不让生成器因设置资产问题崩溃。
    /// </summary>
    /// <remarks>
    /// 复用项：UIScriptGenerateConfigs（输出目录/命名空间/资源档）、三个命名分隔符、ExcludeKeywords、UIEventBindingConfigs。
    /// 新控件契约（ITextView 等）由生成器自身决定，事件配置只用于抬错提示与触发名校验，不改写绑定成员名。
    /// </remarks>
    public static class UIGeneratorSettingsAdapter
    {
        /// <summary>
        /// 按 Prefab 资源路径匹配配置项目并解析生成上下文。
        /// </summary>
        /// <param name="assetPath">Prefab 资源路径（Assets 相对）。</param>
        /// <returns>生成上下文；未命中配置时输出目录为空、命名空间为空。</returns>
        public static UIGenerationContext Resolve(string assetPath)
        {
            string componentSplit = "#";
            string componentEnd = "@";
            string arraySplit = "*";
            string ns = string.Empty;
            string outputDirectory = string.Empty;
            string projectName = string.Empty;
            var fromResources = false;

            try
            {
                componentSplit = UIBindGeneratorSettings.ComCheckSplitName ?? componentSplit;
                componentEnd = UIBindGeneratorSettings.ComCheckEndName ?? componentEnd;
                arraySplit = UIBindGeneratorSettings.ArrayComSplitName ?? arraySplit;

                var configs = UIBindGeneratorSettings.UIScriptGenerateConfigs;
                if (configs != null && !string.IsNullOrEmpty(assetPath))
                {
                    var normalized = assetPath.Replace('\\', '/');
                    UIScriptGenerateData best = null;
                    var bestLength = -1;
                    for (var i = 0; i < configs.Count; i++)
                    {
                        var config = configs[i];
                        if (config == null || string.IsNullOrEmpty(config.UIPrefabRootPath))
                        {
                            continue;
                        }

                        var root = config.UIPrefabRootPath.Replace('\\', '/').TrimEnd('/');
                        if (normalized.StartsWith(root, StringComparison.OrdinalIgnoreCase) && root.Length > bestLength)
                        {
                            best = config;
                            bestLength = root.Length;
                        }
                    }

                    if (best != null)
                    {
                        ns = best.NameSpace ?? string.Empty;
                        outputDirectory = NormalizeDirectory(best.GenerateHolderCodePath);
                        projectName = best.ProjectName ?? string.Empty;
                        fromResources = best.FromResources;
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"UIGENADAPTER: 读取 UIBindGeneratorSettings 失败，回退代码默认项：{exception.Message}");
            }

            return new UIGenerationContext(ns, outputDirectory, projectName, fromResources,
                componentSplit, componentEnd, arraySplit, UIBindGeneratorSettings.EmitControlContracts);
        }

        /// <summary>
        /// 判断节点名是否命中配置的排除关键字（子字符串匹配，跳过整棵子树）。
        /// </summary>
        public static bool IsExcluded(string nodeName)
        {
            if (string.IsNullOrEmpty(nodeName))
            {
                return false;
            }

            try
            {
                var keywords = UIBindGeneratorSettings.ExcludeKeywords;
                if (keywords == null)
                {
                    return false;
                }

                for (var i = 0; i < keywords.Length; i++)
                {
                    if (!string.IsNullOrEmpty(keywords[i])
                        && nodeName.IndexOf(keywords[i], StringComparison.Ordinal) >= 0)
                    {
                        return true;
                    }
                }
            }
            catch (Exception)
            {
                // 设置读取失败不阻断生成：按"无排除项"处理。
            }

            return false;
        }

        /// <summary>
        /// 按组件类型查找事件触发名；未配置时返回空串。
        /// </summary>
        public static string ResolveTriggerName(Type componentType)
        {
            if (componentType == null)
            {
                return string.Empty;
            }

            try
            {
                var configs = UIBindGeneratorSettings.UIEventBindingConfigs;
                if (configs == null)
                {
                    return string.Empty;
                }

                var fullName = componentType.FullName;
                for (var i = 0; i < configs.Count; i++)
                {
                    var config = configs[i];
                    if (config != null && string.Equals(config.ComponentType, fullName, StringComparison.Ordinal))
                    {
                        return config.TriggerName ?? string.Empty;
                    }
                }
            }
            catch (Exception)
            {
                // 设置读取失败不阻断生成。
            }

            return string.Empty;
        }

        private static string NormalizeDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            var normalized = path.Replace('\\', '/').TrimEnd('/');
            return normalized.StartsWith("Assets", StringComparison.Ordinal)
                ? normalized
                : Path.Combine("Assets", normalized).Replace('\\', '/');
        }
    }
}
