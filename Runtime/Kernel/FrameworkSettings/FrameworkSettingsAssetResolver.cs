#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos
{
    /// <summary>
    /// 编辑器下设置资产的定位与归位：期望路径缺失时按类型找回已有配置，
    /// 同目录改名就地同步文件名，异目录复制一份到期望路径，原件一律保留。
    /// </summary>
    /// <remarks>
    /// 归位只做「改名」与「复制」两种动作，绝不删除任何资产：多份候选由调用方决定用哪一份，
    /// 本类不自动挑选、不自行清理。文件在磁盘上但尚未进资产库时 FindAssets 会漏掉，
    /// 此时返回空候选，由 <see cref="FrameworkSettings{T}.LoadSettingSO{TSetting}"/> 的落盘保护处理。
    /// </remarks>
    internal static class FrameworkSettingsAssetResolver
    {
        internal const string ACTION_RENAMED = "renamed";
        internal const string ACTION_COPIED = "copied";

        #region 查找 [FIND]

        /// <summary>
        /// 找出期望路径之外、类型精确匹配的资产路径；按路径排序保证结果确定。
        /// </summary>
        internal static List<string> FindCandidates(Type type, string expectedPath)
        {
            var result = new List<string>();
            string expected = Normalize(expectedPath);

            foreach (string guid in AssetDatabase.FindAssets("t:" + type.Name))
            {
                string path = Normalize(AssetDatabase.GUIDToAssetPath(guid));
                if (string.IsNullOrEmpty(path)) continue;
                if (string.Equals(path, expected, StringComparison.OrdinalIgnoreCase)) continue;

                // t: 按类型名匹配，派生类型也会命中；设置资产必须是精确类型，否则会把别的配置认成改名副本。
                UObject asset = AssetDatabase.LoadAssetAtPath(path, type);
                if (asset != null && asset.GetType() == type) result.Add(path);
            }

            result.Sort(StringComparer.Ordinal);
            return result;
        }

        /// <summary>
        /// 仅从期望路径加载资产，不创建、不搜索。
        /// </summary>
        internal static UObject LoadAtPath(Type type, string expectedPath)
            => AssetDatabase.LoadAssetAtPath(Normalize(expectedPath), type);

        #endregion

        #region 归位 [PLACE]

        /// <summary>
        /// 把一份候选归位到期望路径：同目录改名（保留 GUID），异目录复制（保留原件）。
        /// </summary>
        /// <param name="action">成功时的动作标识：<see cref="ACTION_RENAMED"/> 或 <see cref="ACTION_COPIED"/>。</param>
        /// <param name="error">失败原因；成功时为 null。</param>
        internal static UObject PlaceCandidate(Type type, string expectedPath, string candidatePath,
            out string action, out string error)
        {
            action = null;
            error = null;

            string expected = Normalize(expectedPath);
            string candidate = Normalize(candidatePath);
            if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(candidate))
            {
                error = $"设置资产路径无效：候选 '{candidatePath}'，期望 '{expectedPath}'。";
                return null;
            }

            string candidateFolder = Path.GetDirectoryName(candidate)?.Replace('\\', '/');
            string expectedFolder = Path.GetDirectoryName(expected)?.Replace('\\', '/');
            bool sameFolder = string.Equals(candidateFolder, expectedFolder, StringComparison.OrdinalIgnoreCase);

            // 只在同一目录下才改名：Unity 的 MoveAsset 保留 .meta 与 GUID，等于把改名同步到磁盘；
            // 跨目录的一律复制，原件所在位置和引用都不动。
            if (sameFolder && AssetDatabase.IsOpenForEdit(candidate))
            {
                string moveError = AssetDatabase.MoveAsset(candidate, expected);
                if (string.IsNullOrEmpty(moveError))
                {
                    action = ACTION_RENAMED;
                    AssetDatabase.ImportAsset(expected, ImportAssetOptions.ForceUpdate);
                    UObject renamed = AssetDatabase.LoadAssetAtPath(expected, type);
                    if (renamed != null) return renamed;
                    error = $"{type.Name} 已改名为 {expected}，但资产库未能立即读回。";
                    return null;
                }
                // 改名失败（只读、目标占用等）走复制兜底，不 throws、不删除原件。
            }

            if (!EnsureFolder(expectedFolder))
            {
                error = $"无法为 {type.Name} 创建设置目录：{expectedFolder}。";
                return null;
            }

            if (!AssetDatabase.CopyAsset(candidate, expected))
            {
                error = $"无法把 {type.Name} 从 {candidate} 归位到 {expected}；原件保留，未删除任何资产。";
                return null;
            }

            action = ACTION_COPIED;
            AssetDatabase.ImportAsset(expected, ImportAssetOptions.ForceUpdate);
            UObject copied = AssetDatabase.LoadAssetAtPath(expected, type);
            if (copied != null) return copied;

            error = $"{type.Name} 已复制到 {expected}，但资产库未能立即读回。";
            return null;
        }

        #endregion

        #region 工具 [UTILITY]

        /// <summary>
        /// 候选路径的可读描述，用于告知用户有哪些配置可选。
        /// </summary>
        internal static string Describe(IEnumerable<string> paths)
            => paths == null ? string.Empty : string.Join("、", paths);

        private static string Normalize(string path)
            => string.IsNullOrEmpty(path) ? path : path.Replace('\\', '/').TrimEnd('/');

        /// <summary>
        /// 递归创建资产目录；已存在时直接返回 true。
        /// </summary>
        private static bool EnsureFolder(string assetFolder)
        {
            if (string.IsNullOrEmpty(assetFolder)) return false;
            if (AssetDatabase.IsValidFolder(assetFolder)) return true;

            string parent = Path.GetDirectoryName(assetFolder)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent) || parent == assetFolder) return false;
            if (!EnsureFolder(parent)) return false;

            AssetDatabase.CreateFolder(parent, Path.GetFileName(assetFolder));
            return AssetDatabase.IsValidFolder(assetFolder);
        }

        #endregion
    }
}
#endif
