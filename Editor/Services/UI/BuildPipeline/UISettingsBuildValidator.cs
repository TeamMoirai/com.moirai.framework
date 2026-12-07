using System;
using System.Collections.Generic;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Runtime;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Moirai.Atropos.UI.Editor.BuildPipeline
{
    /// <summary>
    /// 构建期 UI 配置自检：出包前核对后端启用清单（空清单、空槽位、重复标识、描述符/工厂抬错）。
    /// </summary>
    /// <remarks>
    /// 发布构建（非 Development 包）默认开严——配置瑕疵直接挡包；开发构建保持只告警。 <br />
    /// 环境变量 <c>MOIRAI_UI_SETTINGS_STRICT</c> 是显式覆写通道：设为 1 强制开严、0 强制关严，未设置按构建档取默认。 <br />
    /// 运行期构建器对同一批问题本就 fail-fast；本校验把错误提前到出包阶段，并让开发构建不必等启动才看到。
    /// </remarks>
    public sealed class UISettingsBuildValidator : IPreprocessBuildWithReport
    {
        /// <summary>开严开关：1 强制开严、0 强制关严，未设置按构建档取默认（发布构建开严）。</summary>
        public const string STRICT_ENVIRONMENT_VARIABLE = "MOIRAI_UI_SETTINGS_STRICT";

        /// <summary>排在资源清单与存档校验之后。</summary>
        public int callbackOrder => 110;

        /// <inheritdoc />
        public void OnPreprocessBuild(BuildReport report)
        {
            var settings = LoadSettingsWithoutCreating();
            if (settings == null)
            {
                return;
            }

            var problems = CollectProblems(settings);
            if (problems.Count == 0)
            {
                return;
            }

            var detail = string.Join(" ", problems);
            Debug.LogWarning($"[UISettings] {detail}");

            if (IsStrictMode(report))
            {
                throw new BuildFailedException($"UIServiceSettings has unresolved configuration and " +
                    $"strict mode is active ({STRICT_ENVIRONMENT_VARIABLE}); {detail}");
            }
        }

        /// <summary>
        /// 逐项跑配置自检判据，收集要报的问题。
        /// </summary>
        /// <param name="settings">已加载的设置资产（缺资产时不会被调用）。</param>
        /// <returns>待上报的问题清单，全部通过时为空。</returns>
        internal static List<string> CollectProblems(UIServiceSettings settings)
        {
            var problems = new List<string>(4);
            if (settings == null)
            {
                problems.Add("UI 设置资产为空。");
                return problems;
            }

            var handlers = settings.EnabledHandlers;
            if (handlers == null || handlers.Count == 0)
            {
                problems.Add("后端启用清单为空：UIService 装配会在启动时抛 UIException。" +
                             "请在 UIServiceSettings 里至少启用一个后端。");
                return problems;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < handlers.Count; i++)
            {
                var handler = handlers[i];
                if (handler == null)
                {
                    problems.Add($"第 {i + 1} 项后端配置为空槽位：清单含空项时装配失败。");
                    continue;
                }

                var backendId = handler.BackendId;
                if (string.IsNullOrWhiteSpace(backendId))
                {
                    problems.Add($"第 {i + 1} 项后端配置的 BackendId 为空。");
                }
                else if (!ids.Add(backendId))
                {
                    problems.Add($"后端标识 '{backendId}' 在启用清单里重复：重复项会被装配忽略或抬错。");
                }

                IUIBackendDescriptor descriptor = null;
                try
                {
                    descriptor = handler.Descriptor;
                }
                catch (Exception exception)
                {
                    problems.Add($"后端 '{backendId}' 的描述符读取失败：{exception.GetType().Name}。");
                }

                if (descriptor == null)
                {
                    problems.Add($"后端 '{backendId}' 的描述符为空。");
                }
                else if (!string.IsNullOrWhiteSpace(backendId)
                         && !string.Equals(descriptor.Id, backendId, StringComparison.Ordinal))
                {
                    problems.Add($"后端配置标识 '{backendId}' 与描述符标识 '{descriptor.Id}' 不一致。");
                }

                try
                {
                    if (handler.CreateFactory() == null)
                    {
                        problems.Add($"后端 '{backendId}' 的工厂为空。");
                    }
                }
                catch (Exception exception)
                {
                    problems.Add($"后端 '{backendId}' 的工厂创建失败：{exception.GetType().Name}。");
                }
            }

            if (settings.UILayer < 0 || settings.UILayer > 31)
            {
                problems.Add($"统一 UI 层 {settings.UILayer} 超出 0-31 范围。");
            }

            return problems;
        }

        /// <summary>
        /// 是否开严：非 Development 包默认开严；环境变量为显式覆写通道（1 开 / 0 关），未设置按构建档取默认。
        /// </summary>
        /// <param name="report">本次构建报告；未设环境变量时必填。</param>
        /// <returns>开严为真。</returns>
        internal static bool IsStrictMode(BuildReport report)
        {
            var value = Environment.GetEnvironmentVariable(STRICT_ENVIRONMENT_VARIABLE);
            if (!string.IsNullOrEmpty(value))
            {
                return value != "0";
            }

            if (report == null)
            {
                throw new ArgumentNullException(nameof(report),
                    "Build report is required when the strict-mode override variable is unset (the verdict reads the Development bit).");
            }

            return (report.summary.options & BuildOptions.Development) == 0;
        }

        /// <summary>
        /// 只读地取设置资产，资产缺失时不创建。
        /// </summary>
        /// <returns>设置资产；缺失为 <c>null</c>。</returns>
        private static UIServiceSettings LoadSettingsWithoutCreating()
        {
            return Resources.Load<UIServiceSettings>("UIServiceSettings");
        }
    }
}
