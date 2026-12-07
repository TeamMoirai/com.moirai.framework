using System.Collections.Generic;
using UnityEditor.Build;
using UnityEngine;

namespace Moirai.Atropos.Editor
{
    /// <summary>
    /// 序列化兼容门：HybridCLR 热更 DLL 构建前置对账——基线四源类型对账 + 迁移器稳定 ID 对账 + AOT 判定。
    /// </summary>
    /// <remarks>
    /// 挂在 <c>BuildDLLCommand.BuildAndCopyDlls</c> 开头：热更程序集是发布物，构建前把「删除/改名且无迁移保护」「迁移器 ID 缩小」拦下。 <br />
    /// Unity 发布构建另有 <see cref="SerializationBaselineBuildValidator"/>（IPreprocessBuildWithReport）跑同一判据兜底。
    /// </remarks>
    public static class SerializationCompatibilityGate
    {
        /// <summary>
        /// 执行兼容门对账（阻断级问题抛 <see cref="BuildFailedException"/>；告警级仅记 Warning）。
        /// </summary>
        public static void Run()
        {
            SerializationManifest baseline = SerializationManifestScanner.LoadManifest(
                SerializationManifestScanner.BASELINE_PATH);
            if (baseline == null)
            {
                Debug.LogWarning("[SerializationCompatibilityGate] No baseline manifest found at '" +
                                 SerializationManifestScanner.BASELINE_PATH +
                                 "'. Generate and commit it before shipping.");
                return;
            }

            var warnings = new List<string>();
            List<string> problems = SerializationBaselineBuildValidator.CollectProblems(baseline, warnings);

            // 热更程序集内的存档序列化器在 AOT 侧读档前不可解析，一律阻断（出路：移入 AOT 程序集，或在 AOT 侧显式工厂注册）
            problems.AddRange(FindDeclaredSerializerViolations());

            foreach (string warning in warnings)
            {
                Debug.LogWarning("[SerializationCompatibilityGate] " + warning);
            }

            if (problems.Count == 0)
            {
                return;
            }

            string message = "Serialization compatibility gate failed: " + string.Join(" | ", problems);
            Debug.LogError("[SerializationCompatibilityGate] " + message);
            throw new BuildFailedException(message);
        }

        /// <summary>
        /// 全量声明式序列化器的 AOT/热更归属违规（AOT/热更归属判定的唯一收口，热更 DLL 构建与玩家构建共用）。
        /// </summary>
        /// <returns>违规描述集合；无热更程序集或全在 AOT 侧时为空。</returns>
        internal static IReadOnlyList<string> FindDeclaredSerializerViolations()
        {
            return Moirai.Atropos.Save.SaveBackendAotGate.FindHotUpdateViolations(
                CollectDeclaredSerializerTypes(), CollectHotUpdateAssemblies());
        }

        /// <summary>
        /// 采集声明式注册的序列化器实现类型（归属判定输入；测试程序集排除）。
        /// </summary>
        internal static List<System.Type> CollectDeclaredSerializerTypes()
        {
            var types = new List<System.Type>();
            foreach (System.Type type in UnityEditor.TypeCache.GetTypesWithAttribute<Moirai.Atropos.Save.RegisterSerializerAttribute>())
            {
                if (!type.IsAbstract && !string.IsNullOrEmpty(type.FullName) && !IsTestAssembly(type))
                {
                    types.Add(type);
                }
            }

            return types;
        }

        /// <summary>
        /// 热更程序集短名清单（未装 HybridCLR 时为空——归属判定全部豁免）。
        /// </summary>
        private static List<string> CollectHotUpdateAssemblies()
        {
#if HYBRIDCLR_INSTALLED
            return new List<string>(HybridCLR.Editor.SettingsUtil.HotUpdateAssemblyNamesIncludePreserved);
#else
            return new List<string>();
#endif
        }

        private static bool IsTestAssembly(System.Type type)
        {
            string assemblyName = type.Assembly.GetName().Name;
            return !string.IsNullOrEmpty(assemblyName) &&
                   (assemblyName.IndexOf(".Tests", System.StringComparison.Ordinal) >= 0 ||
                    assemblyName.IndexOf("Tests.", System.StringComparison.Ordinal) >= 0);
        }
    }
}
