using System;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace Moirai.Atropos
{
    /// <summary>
    /// 构建期"开严模式"判据的唯一实现：各域 Validator 的 <c>MOIRAI_*_STRICT</c> 环境变量同口径解析。
    /// </summary>
    /// <remarks>
    /// 未设置环境变量时按构建报告的 Development 位裁决（发布构建默认开严）。
    /// 环境变量显式给出时只认 "0" 为关严，其余非空值一律开严。
    /// 无构建报告且环境变量未设置时判不出来——抛 <see cref="ArgumentNullException"/> 而不是当作关严，避免静默漏挡。
    /// </remarks>
    internal static class BuildStrictModePolicy
    {
        /// <summary>
        /// 按环境变量与构建报告裁决开严模式。
        /// </summary>
        internal static bool IsActive(BuildReport report, string environmentVariable)
        {
            if (environmentVariable == null) throw new ArgumentNullException(nameof(environmentVariable));

            string value = Environment.GetEnvironmentVariable(environmentVariable);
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
    }
}
