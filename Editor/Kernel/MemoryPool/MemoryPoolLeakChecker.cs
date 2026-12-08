using System;
using System.Collections.Generic;
using UnityEditor;

namespace Moirai.Atropos
{
    /// <summary>
    /// 退出 Play 时的内存池泄漏检查：仍持有在外对象的池汇总告警一次。
    /// </summary>
    /// <remarks>
    /// 仅编辑器加载（Editor 程序集），零运行时足迹；<see cref="PlayModeStateChange.ExitingPlayMode"/> 时读一次快照。 <br />
    /// 判据是 <see cref="MemoryPoolInfo.UsingCount"/> &gt; 0：MemoryObject 由调用方 Acquire/Release 配对，退出时未归零即漏还。 <br />
    /// 豁免名单在 <see cref="MemoryPoolSetting.LeakCheckIgnoreTypes"/>（全名或短名，序数比较）；不确定是否漏还时先看峰值。
    /// </remarks>
    [InitializeOnLoad]
    internal static class MemoryPoolLeakChecker
    {
        /// <summary>单次汇总最多列出的池数（超出以省略号收口，避免一屏日志）。</summary>
        private const int MAX_REPORTED_POOLS = 8;

        static MemoryPoolLeakChecker()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingPlayMode) return;

            try
            {
                Report();
            }
            catch (Exception ex)
            {
                LogUtility.Warning("[MemoryPool] Leak check failed: {0}", ex.Message);
            }
        }

        /// <summary>
        /// 扫描全部池并汇总告警（无泄漏时静默）。
        /// </summary>
        internal static void Report()
        {
            int count = MemoryPoolRegistry.Count;
            if (count <= 0) return;

            var infos = new MemoryPoolInfo[count];
            MemoryPool.GetAllMemoryPoolInfos(infos);

            IReadOnlyList<string> ignored = MemoryPoolSetting.Instance.LeakCheckIgnoreTypes;
            List<string> offenders = null;
            int leakedPools = 0;
            long leakedObjects = 0;

            for (int i = 0; i < count; i++)
            {
                MemoryPoolInfo info = infos[i];
                if (info.UsingCount <= 0) continue;
                if (IsIgnored(info.Type, ignored)) continue;

                leakedPools++;
                leakedObjects += info.UsingCount;

                if (offenders != null && offenders.Count >= MAX_REPORTED_POOLS) continue;

                offenders ??= new List<string>(MAX_REPORTED_POOLS);
                offenders.Add(StringUtility.Format("{0} x{1}（峰值 {2}）",
                    info.Type.Name, info.UsingCount, info.MaxUsingCount));
            }

            if (leakedPools == 0) return;

            LogUtility.Warning(
                "[MemoryPool] 退出 Play 时仍有 {0} 个池共 {1} 个对象未归还（疑似漏还）：{2}{3}。豁免：MemoryPoolSetting.LeakCheckIgnoreTypes。",
                leakedPools, leakedObjects, string.Join("、", offenders),
                leakedPools > offenders.Count ? "…" : string.Empty);
        }

        private static bool IsIgnored(Type poolType, IReadOnlyList<string> ignored)
        {
            if (ignored == null || ignored.Count == 0) return false;

            string fullName = poolType.FullName;
            string shortName = poolType.Name;

            for (int i = 0; i < ignored.Count; i++)
            {
                string entry = ignored[i];
                if (string.IsNullOrEmpty(entry)) continue;
                if (string.Equals(entry, fullName, StringComparison.Ordinal) ||
                    string.Equals(entry, shortName, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
