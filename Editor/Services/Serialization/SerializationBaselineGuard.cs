using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
        /// 找出基线中已消失的迁移器稳定 ID（W6.1：旧档迁移历史无法对账，阻断级）。
        /// </summary>
        /// <param name="baselineIds">基线记录的稳定 ID 集合。</param>
        /// <param name="currentIds">当前声明的稳定 ID 集合。</param>
        /// <returns>基线有而当前无的 ID（有序）。</returns>
        public static IReadOnlyList<string> FindMissingMigratorIds(
            IEnumerable<string> baselineIds,
            IEnumerable<string> currentIds)
        {
            return FindUnprotectedRemovals(baselineIds, currentIds, _ => false);
        }

        /// <summary>
        /// 找出基线中已删除的 [SaveData] 块键（W6.1：旧档孤儿块，告警级——可能是刻意的数据清理决策）。
        /// </summary>
        /// <param name="baselineKeys">基线记录的块键集合。</param>
        /// <param name="currentKeys">当前声明的块键集合。</param>
        /// <returns>基线有而当前无的块键（有序）。</returns>
        public static IReadOnlyList<string> FindRemovedSaveDataKeys(
            IEnumerable<string> baselineKeys,
            IEnumerable<string> currentKeys)
        {
            return FindUnprotectedRemovals(baselineKeys, currentKeys, _ => false);
        }

        /// <summary>
        /// 找出基线没有而当前声明面新增的类型全名（有序）。
        /// </summary>
        /// <remarks>自动重建的判据输入：新增类型一律放行，出包前顺带把基线补齐到当前声明面；输入须为四源合一后的类型集合。</remarks>
        public static IReadOnlyList<string> FindAdditions(
            IEnumerable<string> baseline,
            IEnumerable<string> current)
        {
            if (baseline == null)
            {
                throw new ArgumentNullException(nameof(baseline));
            }

            if (current == null)
            {
                throw new ArgumentNullException(nameof(current));
            }

            var baselineSet = new HashSet<string>(baseline, StringComparer.Ordinal);
            var additions = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in current)
            {
                if (string.IsNullOrEmpty(name) || baselineSet.Contains(name) || !seen.Add(name))
                {
                    continue;
                }

                additions.Add(name);
            }

            additions.Sort(StringComparer.Ordinal);
            return additions;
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

        /// <summary>
        /// 采集 <see cref="MovedFromAttribute"/> 自述的旧类型全名。
        /// </summary>
        /// <remarks>
        /// 构造实参经 <see cref="CustomAttributeData"/> 读取，不实例化特性。 <br />
        /// 嵌套类型在托管引用里记作「外层类型 + 内层类名」，命名空间尾段与外层类型名无法从串上区分，故各切分点都记为旧名。
        /// </remarks>
        public static ICollection<string> CollectMovedFromNames(IEnumerable<Type> types)
        {
            if (types == null)
            {
                throw new ArgumentNullException(nameof(types));
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (Type type in types)
            {
                foreach (CustomAttributeData data in CustomAttributeData.GetCustomAttributes(type))
                {
                    if (data.AttributeType != typeof(MovedFromAttribute))
                    {
                        continue;
                    }

                    // 四参重载：(autoUpdateAPI, 命名空间, 程序集, 类名)；仅命名空间的重载：类名沿用现名
                    IList<CustomAttributeTypedArgument> arguments = data.ConstructorArguments;
                    if (arguments.Count == 4)
                    {
                        AddMovedFromNames(names, arguments[1].Value as string, arguments[3].Value as string);
                    }
                    else if (arguments.Count == 1)
                    {
                        string sourceNamespace = arguments[0].Value as string;
                        string currentLocalName = type.FullName != null && type.Namespace != null &&
                                                  type.FullName.StartsWith(type.Namespace + ".", StringComparison.Ordinal)
                            ? type.FullName.Substring(type.Namespace.Length + 1)
                            : type.Name;
                        AddMovedFromNames(names, sourceNamespace, currentLocalName);
                        AddMovedFromNames(names, sourceNamespace, type.Name);
                    }
                }
            }

            return names;
        }

        private static void AddMovedFromNames(ISet<string> names, string sourceNamespace, string sourceClassName)
        {
            if (string.IsNullOrEmpty(sourceClassName))
            {
                return;
            }

            string[] segments = string.IsNullOrEmpty(sourceNamespace) ? new string[0] : sourceNamespace.Split('.');
            for (int namespaceSegments = 0; namespaceSegments <= segments.Length; namespaceSegments++)
            {
                string prefix = string.Join(".", segments, 0, namespaceSegments);
                var localName = new string[segments.Length - namespaceSegments + 1];
                Array.Copy(segments, namespaceSegments, localName, 0, segments.Length - namespaceSegments);
                localName[localName.Length - 1] = sourceClassName;
                string joined = string.Join("+", localName);
                names.Add(prefix.Length == 0 ? joined : prefix + "." + joined);
            }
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
    /// 基线审计结果：阻断级问题、告警级发现、纯新增类型全名，及四源采集快照（自动重建复用，避免二次扫描）。
    /// </summary>
    internal sealed class BaselineAuditResult
    {
        /// <summary>阻断级问题清单。</summary>
        public readonly List<string> Problems = new List<string>();

        /// <summary>告警级发现（不阻断构建）。</summary>
        public readonly List<string> Warnings = new List<string>();

        /// <summary>基线没有而当前声明面新增的类型全名（有序）。</summary>
        public readonly List<string> Additions = new List<string>();

        /// <summary>四源快照：[SerializeReference] 可达类型。</summary>
        public IReadOnlyList<string> DeclaredTypes;

        /// <summary>四源快照：存档序列化后端。</summary>
        public IReadOnlyList<SaveBackendEntry> SaveBackends;

        /// <summary>四源快照：[SaveData] 块声明。</summary>
        public IReadOnlyList<SaveDataTypeEntry> SaveDataTypes;

        /// <summary>四源快照：迁移器。</summary>
        public IReadOnlyList<MigratorEntry> Migrators;
    }

    /// <summary>
    /// 构建期序列化基线检查：发布构建中未受保护的改名直接阻断；纯新增差异自动重建基线。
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
                // 首次运行尚无基线：只告警，不阻断（基线由菜单或 Scanner 显式生成后入库）
                Debug.LogWarning("[SerializationBaseline] No baseline manifest found at '" +
                                 SerializationManifestScanner.BASELINE_PATH +
                                 "'. Run the baseline generator and commit it before shipping.");
                return;
            }

            BaselineAuditResult audit = Audit(baseline);
            foreach (string warning in audit.Warnings)
            {
                Debug.LogWarning("[SerializationBaseline] " + warning);
            }

            // 纯新增差异（无任何阻断级问题）：新增类型本就放行，顺带把基线补齐到当前声明面并入库。
            // 存在阻断级问题时绝不重建——重建会把未受保护的删除/ID 缩小洗进新基线，守卫失效。
            if (audit.Problems.Count == 0 && audit.Additions.Count > 0)
            {
                SerializationManifest regenerated = SerializationManifestScanner.BuildManifest(
                    audit.DeclaredTypes, System.DateTime.UtcNow.ToString("yyyy-MM-dd"),
                    audit.SaveBackends, audit.SaveDataTypes, audit.Migrators);
                SerializationManifestScanner.SaveManifest(regenerated, SerializationManifestScanner.BASELINE_PATH);
                Debug.LogWarning("[SerializationBaseline] Baseline regenerated with " + audit.Additions.Count +
                                 " new type(s): " + string.Join(", ", audit.Additions) +
                                 ". Commit it with this change -> " + SerializationManifestScanner.BASELINE_PATH);
            }

            if (audit.Problems.Count == 0)
            {
                return;
            }

            string detail = string.Join(" | ", audit.Problems);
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
        /// 基线对账核心（W6.1 扩展：类型对账四源合一 + 迁移器稳定 ID 缩小阻断 + [SaveData] 块键缩小告警）。
        /// </summary>
        /// <remarks>与构建上下文解耦：发布构建 validator 与 HybridCLR 兼容门（SerializationCompatibilityGate）共用同一判据。</remarks>
        /// <param name="baseline">入库基线清单。</param>
        /// <param name="warnings">告警级发现（不阻断构建）。</param>
        /// <returns>阻断级问题清单。</returns>
        internal static List<string> CollectProblems(SerializationManifest baseline, List<string> warnings)
        {
            BaselineAuditResult audit = Audit(baseline);
            warnings.AddRange(audit.Warnings);
            return audit.Problems;
        }

        /// <summary>
        /// 基线对账完整审计：除阻断级与告警级发现外，另报纯新增类型并携带四源快照（出包前自动重建用）。
        /// </summary>
        internal static BaselineAuditResult Audit(SerializationManifest baseline)
        {
            var result = new BaselineAuditResult();
            List<string> problems = result.Problems;

            // 当前声明面四源合一：[SerializeReference] 宿主/派生 + Save 后端 + [SaveData] 类型 + 迁移器（W6.1）
            IReadOnlyList<string> declared = SerializationManifestScanner.CollectDeclaredTypes();
            IReadOnlyList<SaveBackendEntry> backends = SerializationManifestScanner.CollectSaveBackends();
            IReadOnlyList<SaveDataTypeEntry> saveDataTypes = SerializationManifestScanner.CollectSaveDataTypes();
            IReadOnlyList<MigratorEntry> migrators = SerializationManifestScanner.CollectSaveMigrators();
            result.DeclaredTypes = declared;
            result.SaveBackends = backends;
            result.SaveDataTypes = saveDataTypes;
            result.Migrators = migrators;

            var currentTypes = new HashSet<string>(declared, System.StringComparer.Ordinal);
            foreach (SaveBackendEntry entry in backends)
            {
                currentTypes.Add(entry.TypeName);
            }

            foreach (SaveDataTypeEntry entry in saveDataTypes)
            {
                currentTypes.Add(entry.TypeName);
            }

            foreach (MigratorEntry entry in migrators)
            {
                currentTypes.Add(entry.TypeName);
            }

            var baselineTypes = new HashSet<string>(baseline.Types, System.StringComparer.Ordinal);
            if (baseline.Version >= 3)
            {
                foreach (SaveBackendEntry entry in baseline.SaveBackends)
                {
                    baselineTypes.Add(entry.TypeName);
                }

                foreach (SaveDataTypeEntry entry in baseline.SaveDataTypes)
                {
                    baselineTypes.Add(entry.TypeName);
                }

                foreach (MigratorEntry entry in baseline.Migrators)
                {
                    baselineTypes.Add(entry.TypeName);
                }
            }
            else
            {
                result.Warnings.Add("Baseline manifest v" + baseline.Version + " lacks save-domain sections " +
                             "(save backends, [SaveData] types, migrator IDs); regenerate the baseline to cover the save domain.");
            }

            ICollection<string> movedFromNames = SerializationBaselineGuard.CollectMovedFromNames(
                TypeCache.GetTypesWithAttribute<MovedFromAttribute>());
            IReadOnlyList<string> removed = SerializationBaselineGuard.FindUnprotectedRemovals(
                baselineTypes, currentTypes, movedFromNames.Contains);
            if (removed.Count > 0)
            {
                problems.Add("Baseline types removed without migration protection: " + string.Join(", ", removed));
            }

            if (baseline.Version >= 3)
            {
                // 迁移器稳定 ID 缩小 = 旧档迁移历史无法对账（W6.4 动机闭环），阻断
                var baselineIds = new List<string>();
                foreach (MigratorEntry entry in baseline.Migrators)
                {
                    if (!string.IsNullOrEmpty(entry.MigratorId))
                    {
                        baselineIds.Add(entry.MigratorId);
                    }
                }

                var currentIds = new List<string>();
                foreach (MigratorEntry entry in migrators)
                {
                    if (!string.IsNullOrEmpty(entry.MigratorId))
                    {
                        currentIds.Add(entry.MigratorId);
                    }
                }

                IReadOnlyList<string> missingIds = SerializationBaselineGuard.FindMissingMigratorIds(baselineIds, currentIds);
                if (missingIds.Count > 0)
                {
                    problems.Add("Migrator stable IDs removed (old saves can no longer be reconciled): " +
                                 string.Join(", ", missingIds));
                }

                // [SaveData] 块键缩小 = 旧档孤儿块，告警级（可能是刻意的数据清理决策）
                var baselineKeys = new List<string>();
                foreach (SaveDataTypeEntry entry in baseline.SaveDataTypes)
                {
                    if (!string.IsNullOrEmpty(entry.Key))
                    {
                        baselineKeys.Add(entry.Key);
                    }
                }

                var currentKeys = new List<string>();
                foreach (SaveDataTypeEntry entry in saveDataTypes)
                {
                    if (!string.IsNullOrEmpty(entry.Key))
                    {
                        currentKeys.Add(entry.Key);
                    }
                }

                IReadOnlyList<string> removedKeys = SerializationBaselineGuard.FindRemovedSaveDataKeys(baselineKeys, currentKeys);
                if (removedKeys.Count > 0)
                {
                    result.Warnings.Add("Save data block keys removed (old saves will keep orphan blocks): " +
                                 string.Join(", ", removedKeys));
                }
            }

            IReadOnlyList<NullBackendFinding> nullBackends = SerializationBaselineGuard.FindNullBackends(
                SerializationSettingsAssetScanner.CollectNullBackends());
            if (nullBackends.Count > 0)
            {
                problems.Add("Settings assets have null required backend references: " +
                             string.Join(", ", nullBackends.Select(finding => finding.AssetPath + " -> " + finding.FieldPath)));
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

            // 纯新增类型（基线无、当前有）：自动重建的判据输入（新增一律放行，只补清单）
            result.Additions.AddRange(SerializationBaselineGuard.FindAdditions(baselineTypes, currentTypes));

            return result;
        }
    }
}
