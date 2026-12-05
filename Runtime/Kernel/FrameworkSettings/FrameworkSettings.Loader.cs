#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos
{
    public partial class FrameworkSettings<T>
    {
        // 重入标记：本方法自己的 CreateAsset 会同步派发 projectChanged，订阅方可能立刻回头读同一份设置。
        private static bool s_IsLoading;
        // 跳过创建时只报一次：导入期的设置访问是反复的，别把原来的递归换成刷屏
        private static string s_SkippedCreatePath;

        /// <summary>加载或创建设置文件，新创建时通过 onNewAsset 回调初始化。</summary>
        // ReSharper disable once InconsistentNaming
        public static TSetting LoadSettingSO<TSetting>(string settingPath, Action<TSetting> onNewAsset = null) where TSetting : ScriptableObject
        {
            // 重入期间资产还没进库，再查一遍只会再造一次、再派发一次 → 同步自递归，可把编辑器钉死在导入阶段。
            // 重入一律按「暂不可用」返回 null，让调用方降级，绝不叠加。
            if (s_IsLoading) return null;

            s_IsLoading = true;
            try
            {
                return LoadSettingSOCore(settingPath, onNewAsset);
            }
            finally
            {
                s_IsLoading = false;
            }
        }

        private static TSetting LoadSettingSOCore<TSetting>(string settingPath, Action<TSetting> onNewAsset) where TSetting : ScriptableObject
        {
            Type type = typeof(TSetting);
            string normalizedPath = settingPath.Replace('\\', '/');

            #region 期望路径命中（保留重复资产诊断，只报告不代删）

            TSetting atExpectedPath = AssetDatabase.LoadAssetAtPath<TSetting>(normalizedPath);
            if (atExpectedPath != null)
            {
                ReportDuplicateAssets(type, normalizedPath);
                s_SkippedCreatePath = null;
                return atExpectedPath;
            }

            #endregion

            #region 期望路径缺失：找回已有配置，绝不新建副本

            List<string> candidates = FrameworkSettingsAssetResolver.FindCandidates(type, normalizedPath);
            if (candidates.Count == 1)
            {
                // 唯一候选：同目录改名就地同步，异目录复制一份到期望路径；原件保留。
                TSetting placed = FrameworkSettingsAssetResolver.PlaceCandidate(
                    type, normalizedPath, candidates[0], out string action, out string error) as TSetting;
                if (placed != null)
                {
                    s_SkippedCreatePath = null;
                    Debug.Log($"[FrameworkSettings] {type.Name} {DescribeAction(action)}：" +
                        $"{candidates[0]} → {normalizedPath}；原配置保留，未删除任何资产。");
                    return placed;
                }

                // 归位失败（只读包 / 资产库异常）时退回候选本身，也不拿空实例顶掉用户配置。
                s_SkippedCreatePath = null;
                Debug.LogWarning(error);
                return AssetDatabase.LoadAssetAtPath<TSetting>(candidates[0]);
            }

            if (candidates.Count > 1)
            {
                // 多份候选不由加载器擅自挑：不复制、不删除、不新建；先返回一份让编辑器可用，
                // 由 Framework Settings 窗口把选择权交给用户，用户挑定后再复制一份到期望路径。
                s_SkippedCreatePath = null;
                Debug.LogWarning(
                    $"{type.Name} 在期望路径 {normalizedPath} 缺失，但找到 {candidates.Count} 份候选：" +
                    $"{FrameworkSettingsAssetResolver.Describe(candidates)}。" +
                    "未创建/删除任何资产；请在 Framework Settings 窗口选择一份复制到期望路径。");
                return AssetDatabase.LoadAssetAtPath<TSetting>(candidates[0]);
            }

            #endregion

            #region 无候选：确保目录存在

            string parentDir = Path.GetDirectoryName(normalizedPath);
            if (parentDir == null)
            {
                Debug.LogError("无效的设置路径：" + settingPath);
                return null;
            }

            // 多层目录创建
            if (!Directory.Exists(parentDir))
            {
                Directory.CreateDirectory(parentDir);
                Thread.Sleep(100); // 防止文件系统延迟
            }

            #endregion

            #region 创建配置文件

            // 资产库查不到 ≠ 资产不存在：项目导入 / 域重载途中 FindAssets 会漏掉已落盘的文件。
            // 此时 CreateAsset 会覆盖用户配置、重生成 meta GUID，并再次派发 projectChanged 回到本方法。
            if (File.Exists(Path.GetFullPath(normalizedPath)))
            {
                var onDisk = AssetDatabase.LoadAssetAtPath<TSetting>(normalizedPath);
                if (onDisk == null && s_SkippedCreatePath != normalizedPath)
                {
                    s_SkippedCreatePath = normalizedPath;
                    // 仍按失败返回（本类禁用 LogUtility，见类注释）：宁可不给值，也不拿空实例顶掉用户盘上的那份
                    Debug.LogWarning($"{type.Name} 资产文件已在磁盘上但资产库尚未导入，本次跳过创建：{normalizedPath}");
                }

                return onDisk;
            }

            TSetting setting = CreateInstance<TSetting>();
            onNewAsset?.Invoke(setting);
            AssetDatabase.CreateAsset(setting, normalizedPath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"创建{type.Name}，路径:{normalizedPath}");
            return setting;

            #endregion
        }

        /// <summary>
        /// 报告同类型的其它资产：本方法是"读一次配置"的公共入口，静默删用户资产不可接受，
        /// 同名类型存两份合法用法不少（分平台、A/B、包内默认 + 项目覆盖），如实报风险即可。
        /// </summary>
        private static void ReportDuplicateAssets(Type type, string settingPath)
        {
            string duplicatePaths = null;
            foreach (string guid in AssetDatabase.FindAssets($"t:{type.Name}"))
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.Equals(assetPath, settingPath, StringComparison.OrdinalIgnoreCase)) continue;
                duplicatePaths = duplicatePaths == null ? assetPath : duplicatePaths + "、" + assetPath;
            }

            if (duplicatePaths == null) return;
            Debug.LogError(
                $"{type.Name} 存在多份资产。期望路径：{settingPath}；另有：{duplicatePaths}。" +
                "打包时 Resources.Load 取到哪一份不确定，请自行确认并保留唯一副本" +
                "（本方法不会代你删除任何资产）。");
        }

        private static string DescribeAction(string action)
            => action == FrameworkSettingsAssetResolver.ACTION_RENAMED ? "改名同步" : "复制到期望路径";

        /// <summary>
        /// 获取资源数据库中给定类型的所有实例。
        /// </summary>
        private static TSetting[] GetAllSettings<TSetting>() where TSetting : ScriptableObject
        {
            // 参考自 https://answers.unity.com/questions/1425758/how-can-i-find-all-instances-of-a-scriptable-objec.html
            string[] guids = AssetDatabase.FindAssets("t:" + typeof(T).Name);
            TSetting[] results = new TSetting[guids.Length];
            for (int i = 0; i < guids.Length; i++) // 可能会得到优化
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                results[i] = AssetDatabase.LoadAssetAtPath<TSetting>(path);
            }

            return results;
        }
    }
}
#endif