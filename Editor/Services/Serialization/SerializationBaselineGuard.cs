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
    /// AOT 覆盖校验：清单中类型所属程序集必须被 link.xml 覆盖。
    /// </summary>
    /// <remarks>纯集合判据与 IO 校验分离，便于在 EditMode 中无 Unity 构建上下文验证。</remarks>
    public static class SerializationAotCoverageValidator
    {
        /// <summary>一个程序集的覆盖检查结果。</summary>
        public sealed class CoverageFinding
        {
            /// <summary>程序集短名。</summary>
            public string AssemblyName { get; }

            /// <summary>是否被 link.xml 覆盖。</summary>
            public bool IsCovered { get; }

            /// <summary>构造检查结果。</summary>
            public CoverageFinding(string assemblyName, bool isCovered)
            {
                AssemblyName = assemblyName;
                IsCovered = isCovered;
            }
        }

        /// <summary>筛出未被覆盖的程序集。</summary>
        public static IReadOnlyList<CoverageFinding> FindUncovered(IEnumerable<CoverageFinding> findings)
        {
            if (findings == null)
            {
                throw new System.ArgumentNullException(nameof(findings));
            }

            var uncovered = new List<CoverageFinding>();
            foreach (CoverageFinding finding in findings)
            {
                if (finding != null && !finding.IsCovered)
                {
                    uncovered.Add(finding);
                }
            }

            return uncovered;
        }
    }

    /// <summary>
    /// 构建期序列化基线检查：发布构建中未受保护的改名直接阻断。
    /// </summary>
    public sealed class SerializationBaselineBuildValidator : IPreprocessBuildWithReport
    {
        /// <summary>AOT / 序列化基线的严格模式覆写变量（1 强制开严、0 强制关严）。</summary>
        public const string STRICT_ENVIRONMENT_VARIABLE = "MOIRAI_SERIALIZATION_STRICT";

        /// <summary>
        /// 是否严格模式：环境变量优先，未设置时按构建档（非 Development 开严）。
        /// </summary>
        internal static bool IsStrict(BuildReport report)
        {
            string value = System.Environment.GetEnvironmentVariable(STRICT_ENVIRONMENT_VARIABLE);
            if (!string.IsNullOrEmpty(value))
            {
                return value != "0";
            }

            if (report == null)
            {
                return true;
            }

            return (report.summary.options & BuildOptions.Development) == 0;
        }

        /// <inheritdoc />
        public int callbackOrder => 101;

        /// <inheritdoc />
        public void OnPreprocessBuild(BuildReport report)
        {
            SerializationManifest baseline = SerializationManifestScanner.LoadManifest(
                SerializationManifestScanner.BASELINE_PATH);
            if (baseline == null)
            {
                // 首次运行尚无基线：只告警，不阻断（.base line 由 Scanner 显式生成后入库）
                Debug.LogWarning("[SerializationBaseline] No baseline manifest found at '" +
                                 SerializationManifestScanner.BASELINE_PATH +
                                 "'. Run the baseline generator and commit it before shipping.");
                return;
            }

            var problems = new List<string>();

            IReadOnlyList<string> current = SerializationManifestScanner.CollectDeclaredTypes();
            IReadOnlyList<string> removed = SerializationBaselineGuard.FindUnprotectedRemovals(
                baseline.Types, current, HasMovedFromMigration);
            if (removed.Count > 0)
            {
                problems.Add("Baseline types removed without migration protection: " + string.Join(", ", removed));
            }

            IReadOnlyList<string> requiredAssemblies = SerializationManifestScanner.CollectRequiredAssemblies();
            IReadOnlyList<string> linkXmlPaths = LinkXmlCoverageParser.FindProjectLinkXmlPaths();
            IReadOnlyList<LinkXmlCoverageParser.AssemblyCoverage> declarations =
                LinkXmlCoverageParser.CollectDeclarations(linkXmlPaths);
            var covered = new HashSet<string>();
            foreach (LinkXmlCoverageParser.AssemblyCoverage declaration in declarations)
            {
                covered.Add(declaration.AssemblyName);
            }

            var uncovered = new List<string>();
            foreach (string assembly in requiredAssemblies)
            {
                if (!covered.Contains(assembly))
                {
                    uncovered.Add(assembly);
                }
            }

            if (uncovered.Count > 0)
            {
                problems.Add("Assemblies with [SerializeReference] backends lack effective link.xml: " +
                             string.Join(", ", uncovered));
            }

            if (problems.Count == 0)
            {
                return;
            }

            string detail = string.Join(" | ", problems);
            string message = "Serialization baseline / AOT coverage problem(s): " + detail;
            if (!IsStrict(report))
            {
                Debug.LogWarning("[SerializationBaseline] " + message + " (dev build: warning only)");
                return;
            }

            Debug.LogError("[SerializationBaseline] " + message);
            throw new BuildFailedException(message);
        }

        /// <summary>
        /// 当前类型集合中是否存在与旧名同全名的类型——即改名后旧名已无类型承接且无迁移标记时判失败。
        /// </summary>
        /// <remarks>
        /// Unity 的 <c>[MovedFrom]</c> 不向外暴露旧名（构造参数私有），无法反射判断"指向哪个旧名"。 <br />
        /// 因此迁移保护统一收敛到显式声明：<c>[MovedFrom]</c> 打在新类型上时，其类型全名本身就是可查证据； <br />
        /// 旧名到新名的映射由基线清单维护（改名时把旧名替换为新名并记 [MovedFrom]），此处只判定当前是否仍解析得到旧名。
        /// </remarks>
        private static bool HasMovedFromMigration(string oldName)
        {
            // 旧名仍可解析成类型 = 兼容别名仍在（含 [MovedFrom] 场景），视为已保护
            return !string.IsNullOrEmpty(oldName)
                   && System.Type.GetType(oldName) != null;
        }
    }
}
