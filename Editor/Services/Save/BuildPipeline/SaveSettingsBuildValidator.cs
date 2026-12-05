using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 构建期存档配置自检：出包前复用运行期判据，报出占位密钥与无效的默认序列化后端引用。
    /// </summary>
    /// <remarks>
    /// 发布构建（非 Development 包）默认开严——配置瑕疵直接挡包；开发构建保持只告警，不干扰日常出包调试。 <br />
    /// 环境变量是显式覆写通道：设为 <c>1</c> 强制开严（含开发构建），设为 <c>0</c> 强制关严（发布构建也放行，责任自负）， <br />
    /// 未设置时按构建档取默认。 <br />
    /// 运行期刻意不拦：已有存档可能正是用占位密钥写下的，把它升级成打不开的存档比配置没改更糟； <br />
    /// 默认后端引用为 null 或 ID 未注册同理——写得出读不回，故必须在出包前说一次。
    /// </remarks>
    public class SaveSettingsBuildValidator : IPreprocessBuildWithReport
    {
        /// <summary>开严开关：显式覆写通道——1 强制开严、0 强制关严，未设置按构建档取默认（发布构建开严）。</summary>
        public const string STRICT_ENVIRONMENT_VARIABLE = "MOIRAI_SAVE_SETTINGS_STRICT";

        /// <summary>排在资源清单生成之后：配置问题该在产物落盘后再报。</summary>
        public int callbackOrder => 100;

        /// <inheritdoc />
        public void OnPreprocessBuild(BuildReport report)
        {
            SaveServiceSettings settings = LoadSettingsWithoutCreating();
            if (settings == null)
            {
                return;
            }

            List<string> problems = CollectProblems(settings);
            if (problems.Count == 0)
            {
                return;
            }

            string detail = string.Join(" ", problems);
            Debug.LogWarning($"[SaveSettings] {detail}");

            if (IsStrictMode(report))
            {
                throw new BuildFailedException($"SaveServiceSettings has unresolved configuration and " +
                    $"strict mode is active ({STRICT_ENVIRONMENT_VARIABLE}); {detail}");
            }
        }

        /// <summary>
        /// 逐项跑配置自检判据，收集要报的问题。
        /// </summary>
        /// <param name="settings">已加载的设置资产（缺资产时不会被调用）。</param>
        /// <returns>待上报的问题清单，全部通过时为空。</returns>
        private static List<string> CollectProblems(SaveServiceSettings settings)
        {
            var problems = new List<string>(2);

            if (settings.UsesPlaceholderSaveKey)
            {
                problems.Add("存档密钥仍是出厂占位值（SECURITY: 发布前替换为项目专属口令与盐），当前加密等价于不加密；" +
                             "详见 SaveServiceSettings → AESEncryptedSaveHandler → StaticSaveKeyProvider。");
            }

            if (!settings.DefaultBackendResolves(out string configuredName))
            {
                problems.Add($"默认序列化后端引用为 null，或其 BackendId 未在 SaveSerializerRegistry 注册（当前：'{configuredName}'），" +
                             "存档块会写得出读不回；详见 SaveServiceSettings → Default Backend。");
            }

#if HYBRIDCLR_INSTALLED
            // D2（方案 W6.3）：settings 引用后端必须位于 AOT 程序集（热更程序集内的实现在 AOT 侧读档前不存在）
            System.Type serializerType = settings.m_DefaultSerializer != null
                ? settings.m_DefaultSerializer.GetType()
                : null;
            if (serializerType != null)
            {
                System.Collections.Generic.IReadOnlyList<string> violations = SaveBackendAotGate.FindHotUpdateViolations(
                    new[] { serializerType }, HybridCLR.Editor.SettingsUtil.HotUpdateAssemblyNamesIncludePreserved);
                foreach (string violation in violations)
                {
                    problems.Add(violation);
                }
            }
#endif

            return problems;
        }

        /// <summary>
        /// 是否开严：非 Development 包默认开严；环境变量为显式覆写通道（1 开 / 0 关），未设置按构建档取默认。
        /// </summary>
        /// <remarks>
        /// 判据取自本次构建的 <see cref="BuildOptions"/>（<c>Development</c> 位），不读编辑器全局态—— <br />
        /// 编辑器进程里 <c>Debug.isDebugBuild</c> 反映的是 Editor 的 Development Override，不是本次目标包的构建档。
        /// </remarks>
        internal static bool IsStrictMode(BuildReport report)
        {
            string value = Environment.GetEnvironmentVariable(STRICT_ENVIRONMENT_VARIABLE);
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
        /// <remarks>
        /// 刻意不走 <see cref="FrameworkSettings{T}.Instance"/>：那条路径在资产缺失时会新建并写入一份。
        /// </remarks>
        private static SaveServiceSettings LoadSettingsWithoutCreating()
        {
            return Resources.Load<SaveServiceSettings>("SaveServiceSettings");
        }
    }
}
