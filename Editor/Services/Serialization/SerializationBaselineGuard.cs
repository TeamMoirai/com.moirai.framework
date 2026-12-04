using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace Moirai.Atropos.Editor
{
    /// <summary>
    /// 序列化基线守卫：基线中的类型消失且无 <see cref="MovedFromAttribute"/> 迁移保护时阻断发布构建。
    /// </summary>
    /// <remarks>
    /// 项目尚未发布，基线之后的改名才需要迁移保护；新增类型一律放行。 <br />
    /// 比对是纯集合逻辑，类型清单由 Scanner 从 C# 声明与设置资产双向生成，避免依赖资产导入时机。
    /// </remarks>
    public static class SerializationBaselineGuard
    {
        /// <summary>
        /// 找出基线中已消失且没有迁移保护的类型。
        /// </summary>
        /// <param name="baseline">基线类型全名集合。</param>
        /// <param name="current">当前类型全名集合。</param>
        /// <param name="hasMigrationFor">判定某旧名是否有迁移保护（如 <c>[MovedFrom]</c>）的回调。</param>
        /// <returns>未受保护的消失类型（有序）。</returns>
        public static IReadOnlyList<string> FindUnprotectedRemovals(
            IEnumerable<string> baseline,
            IEnumerable<string> current,
            Func<string, bool> hasMigrationFor)
        {
            if (baseline == null)
            {
                throw new ArgumentNullException(nameof(baseline));
            }

            if (current == null)
            {
                throw new ArgumentNullException(nameof(current));
            }

            if (hasMigrationFor == null)
            {
                throw new ArgumentNullException(nameof(hasMigrationFor));
            }

            var currentSet = new HashSet<string>(current, StringComparer.Ordinal);
            var removals = new List<string>();
            foreach (string oldName in baseline)
            {
                if (string.IsNullOrEmpty(oldName) || currentSet.Contains(oldName) || hasMigrationFor(oldName))
                {
                    continue;
                }

                removals.Add(oldName);
            }

            return removals;
        }

        /// <summary>
        /// 找出必需却为 null 的后端引用。
        /// </summary>
        /// <param name="findings">扫描到的 null 后端候选。</param>
        /// <returns>应判为缺陷的引用集合。</returns>
        public static IReadOnlyList<NullBackendFinding> FindNullBackends(IEnumerable<NullBackendFinding> findings)
        {
            if (findings == null)
            {
                throw new ArgumentNullException(nameof(findings));
            }

            var invalid = new List<NullBackendFinding>();
            foreach (NullBackendFinding finding in findings)
            {
                if (finding != null && finding.IsRequired)
                {
                    invalid.Add(finding);
                }
            }

            return invalid;
        }
    }

    /// <summary>
    /// 设置资产上的一处 null 后端引用（构造即表示字段读到了 null；<paramref name="isRequired"/> 决定是否判缺陷）。
    /// </summary>
    public sealed class NullBackendFinding
    {
        /// <summary>资产路径（相对工程根）。</summary>
        public string AssetPath { get; }

        /// <summary>字段路径（SerializedProperty.propertyPath）。</summary>
        public string FieldPath { get; }

        /// <summary>该后端是否为必需（可选后端允许为 null）。</summary>
        public bool IsRequired { get; }

        /// <summary>构造一处发现。</summary>
        public NullBackendFinding(string assetPath, string fieldPath, bool isRequired)
        {
            AssetPath = assetPath;
            FieldPath = fieldPath;
            IsRequired = isRequired;
        }
    }

    /// <summary>
    /// 构建期序列化基线检查：发布构建中未受保护的改名直接阻断。
    /// </summary>
    public sealed class SerializationBaselineBuildValidator : IPreprocessBuildWithReport
    {
        /// <inheritdoc />
        public int callbackOrder => 101;

        /// <inheritdoc />
        public void OnPreprocessBuild(BuildReport report)
        {
            // 基线清单与当前清单由 W2.1 Scanner 生成；当前仅落地集合判据与构建挂点，
            // 待 Scanner 产出可复现 manifest 后在此处接入 FindUnprotectedRemovals。
        }
    }
}
