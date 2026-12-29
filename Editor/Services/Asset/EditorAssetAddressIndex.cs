using System;
using System.Collections.Generic;
using UnityEditor;
using YooAsset.Editor;

namespace Moirai.Atropos.Asset
{
    /// <summary>
    /// 编辑态资源地址索引：从 YooAsset 收集器配置构建「定位地址 ↔ GUID」分表，供 <see cref="AssetService"/> 编辑直读使用。
    /// </summary>
    /// <remarks>
    /// 仅编辑器加载时登记，延迟到首次查询才按包构建并缓存；收集器设置变更（projectChanged / Undo）或未保存脏标记变化时失效。 <br />
    /// 可寻址包用寻址规则产出地址（与运行时清单一致）；非可寻址包沿用资产路径作为 location（YooAsset 运行时口径）。 <br />
    /// 索引只读收集器数据，不依赖资源服务已初始化，也不进入运行期程序集。
    /// </remarks>
    internal sealed class EditorAssetAddressIndex : IAssetEditorAddressIndex
    {
        #region 缓存 [CACHE]

        private sealed class PackageTable
        {
            public readonly Dictionary<string, string> GuidByLocation = new Dictionary<string, string>(StringComparer.Ordinal);
            public readonly Dictionary<string, string> LocationByGuid = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        private static readonly Dictionary<string, PackageTable> s_Tables = new Dictionary<string, PackageTable>(StringComparer.Ordinal);
        private static bool s_HasTestOverride;
        private static EditorAssetAddressIndex s_Instance;

        #endregion

        #region 注册与失效 [REGISTRATION & INVALIDATION]

        /// <summary>
        /// 域加载即登记到 AssetService，并挂接项目变更与撤销重做失效。
        /// </summary>
        [InitializeOnLoadMethod]
        private static void Register()
        {
            s_Instance ??= new EditorAssetAddressIndex();
            AssetService.Internal_RegisterEditorAddressIndex(s_Instance);
            EditorApplication.projectChanged -= Invalidate;
            EditorApplication.projectChanged += Invalidate;
            Undo.undoRedoPerformed -= Invalidate;
            Undo.undoRedoPerformed += Invalidate;
        }

        /// <summary>
        /// 清空全部包索引缓存；下一次查询按最新收集器配置重建。
        /// </summary>
        internal static void Invalidate()
        {
            s_Tables.Clear();
            s_HasTestOverride = false;
        }

        #endregion

        #region 构造函数 [CONSTRUCTOR]

        private EditorAssetAddressIndex()
        {
        }

        #endregion

        #region 查询 [LOOKUP]

        /// <inheritdoc />
        public bool TryGetGuidByLocation(string location, string packageName, out string guid)
        {
            guid = null;
            if (string.IsNullOrEmpty(location)) return false;

            PackageTable table = GetOrBuildTable(packageName);
            return table != null && table.GuidByLocation.TryGetValue(location, out guid);
        }

        /// <inheritdoc />
        public bool TryGetLocationByGuid(string guid, string packageName, out string location)
        {
            location = null;
            if (string.IsNullOrEmpty(guid)) return false;

            PackageTable table = GetOrBuildTable(packageName);
            return table != null && table.LocationByGuid.TryGetValue(guid, out location);
        }

        #endregion

        #region 构建 [BUILD]

        private static PackageTable GetOrBuildTable(string packageName)
        {
            string resolvedPackageName = ResolvePackageName(packageName);
            if (string.IsNullOrEmpty(resolvedPackageName)) return null;

            // 收集器处于未保存编辑态时配置可能在每次修改后继续变化：
            // 不读写缓存，始终按当前配置重建，避免脏态下第二次修改仍命中旧索引。
            if (!s_HasTestOverride && IsCollectorDirty())
            {
                s_Tables.Clear();
                return BuildPackageTable(resolvedPackageName);
            }

            if (s_Tables.TryGetValue(resolvedPackageName, out PackageTable existing))
            {
                return existing;
            }

            PackageTable built = BuildPackageTable(resolvedPackageName);
            s_Tables[resolvedPackageName] = built;
            return built;
        }

        private static bool IsCollectorDirty()
        {
            try
            {
                return BundleCollectorSettingData.IsDirty;
            }
            catch (Exception exception)
            {
                LogUtility.Warning("[EditorAssetAddressIndex] 读取收集器脏标记失败，按未脏处理：{0}", exception.Message);
                return false;
            }
        }

        private static string ResolvePackageName(string packageName)
        {
            if (!string.IsNullOrEmpty(packageName)) return packageName;

            try
            {
                IAssetService backend = AssetServiceSettings.AssetBackend;
                if (backend != null && !string.IsNullOrEmpty(backend.DefaultPackageName))
                {
                    return backend.DefaultPackageName;
                }
            }
            catch (Exception exception)
            {
                // 设置资产尚未就绪：沿用 YooAsset 默认包名兜底。
                LogUtility.Warning("[EditorAssetAddressIndex] 读取资源设置默认包名失败，回退 YooAsset 默认包：{0}", exception.Message);
            }

            return "Default";
        }

        private static PackageTable BuildPackageTable(string packageName)
        {
            var table = new PackageTable();
            try
            {
                if (!BundleCollectorSettingData.HasSettingAsset()) return table;
                BundleCollectorPackage package = BundleCollectorSettingData.Setting?.GetPackage(packageName);
                if (package == null) return table;

                IAssetIgnoreRule ignoreRule = TryGetIgnoreRule(package.IgnoreRuleName);
                bool addressable = package.EnableAddressable;

                List<BundleCollectorGroup> groups = package.Groups;
                if (groups == null) return table;

                for (int g = 0; g < groups.Count; g++)
                {
                    BundleCollectorGroup group = groups[g];
                    if (group == null || !IsGroupActive(group)) continue;

                    List<BundleCollector> collectors = group.Collectors;
                    if (collectors == null) continue;

                    for (int c = 0; c < collectors.Count; c++)
                    {
                        BundleCollector collector = collectors[c];
                        if (collector == null || collector.CollectorType != ECollectorType.MainAssetCollector) continue;
                        AddCollector(table, group, collector, ignoreRule, addressable);
                    }
                }
            }
            catch (Exception exception)
            {
                // 收集器配置在编辑中可能暂时不完整或包名未收录：返回已收集部分，不让预览/工具面板因配置错误炸开。
                LogUtility.Warning("[EditorAssetAddressIndex] 构建包 '{0}' 的地址索引失败：{1}", packageName, exception.Message);
            }
            return table;
        }

        private static void AddCollector(PackageTable table, BundleCollectorGroup group, BundleCollector collector,
            IAssetIgnoreRule ignoreRule, bool addressable)
        {
            if (string.IsNullOrEmpty(collector.CollectPath)) return;

            IAssetFilterRule filterRule = TryGetFilterRule(collector.FilterRuleName);
            if (filterRule == null)
            {
                LogUtility.Warning("[EditorAssetAddressIndex] 收集器 '{0}' 的过滤规则 '{1}' 不可用，跳过该收集器", collector.CollectPath, collector.FilterRuleName);
                return;
            }

            IAddressRule addressRule = null;
            if (addressable)
            {
                addressRule = TryGetAddressRule(collector.AddressRuleName);
                if (addressRule == null)
                {
                    LogUtility.Warning("[EditorAssetAddressIndex] 收集器 '{0}' 的地址规则 '{1}' 不可用，跳过该收集器", collector.CollectPath, collector.AddressRuleName);
                    return;
                }
            }

            string[] assetPaths;
            try
            {
                if (AssetDatabase.IsValidFolder(collector.CollectPath))
                {
                    assetPaths = EditorAssetUtility.FindAssets(filterRule.FindAssetType, collector.CollectPath);
                }
                else
                {
                    assetPaths = new[] { collector.CollectPath };
                }
            }
            catch (Exception exception)
            {
                LogUtility.Warning("[EditorAssetAddressIndex] 枚举收集器 '{0}' 资产失败：{1}", collector.CollectPath, exception.Message);
                return;
            }

            for (int i = 0; i < assetPaths.Length; i++)
            {
                string assetPath = assetPaths[i];
                if (string.IsNullOrEmpty(assetPath)) continue;

                EditorAssetInfo assetInfo;
                try
                {
                    assetInfo = new EditorAssetInfo(assetPath);
                }
                catch (Exception exception)
                {
                    LogUtility.Warning("[EditorAssetAddressIndex] 读取资产信息失败，跳过 '{0}'：{1}", assetPath, exception.Message);
                    continue;
                }

                if (ignoreRule != null && ignoreRule.IsIgnoreAsset(assetInfo)) continue;

                bool isCollectAsset;
                try
                {
                    isCollectAsset = filterRule.IsCollectAsset(new AssetFilterRuleData(
                        assetPath, collector.CollectPath, group.GroupName, collector.UserData));
                }
                catch (Exception exception)
                {
                    LogUtility.Warning("[EditorAssetAddressIndex] 过滤规则判断失败，跳过 '{0}'：{1}", assetPath, exception.Message);
                    continue;
                }
                if (!isCollectAsset) continue;

                string location;
                if (addressable)
                {
                    try
                    {
                        location = addressRule.GetAssetAddress(new AddressRuleData(
                            assetPath, collector.CollectPath, group.GroupName, collector.UserData));
                    }
                    catch (Exception exception)
                    {
                        LogUtility.Warning("[EditorAssetAddressIndex] 地址规则计算失败，跳过 '{0}'：{1}", assetPath, exception.Message);
                        continue;
                    }
                }
                else
                {
                    location = assetPath;
                }

                if (string.IsNullOrEmpty(location)) continue;

                string guid = assetInfo.AssetGUID;
                if (string.IsNullOrEmpty(guid)) continue;

                if (!table.GuidByLocation.ContainsKey(location))
                {
                    table.GuidByLocation.Add(location, guid);
                }
                if (!table.LocationByGuid.ContainsKey(guid))
                {
                    table.LocationByGuid.Add(guid, location);
                }
            }
        }

        private static bool IsGroupActive(BundleCollectorGroup group)
        {
            try
            {
                IGroupActiveRule activeRule = BundleCollectorSettingData.GetGroupActiveRuleInstance(group.ActiveRuleName);
                return activeRule == null || activeRule.IsActiveGroup(new GroupActiveRuleData(group.GroupName));
            }
            catch (Exception exception)
            {
                LogUtility.Warning("[EditorAssetAddressIndex] 分组活跃规则 '{0}' 计算失败（组 '{1}'）：{2}", group.ActiveRuleName, group.GroupName, exception.Message);
                return false;
            }
        }

        private static IAssetIgnoreRule TryGetIgnoreRule(string ruleName)
        {
            try
            {
                return string.IsNullOrEmpty(ruleName) ? null : BundleCollectorSettingData.GetAssetIgnoreRuleInstance(ruleName);
            }
            catch (Exception exception)
            {
                LogUtility.Warning("[EditorAssetAddressIndex] 获取忽略规则 '{0}' 实例失败：{1}", ruleName, exception.Message);
                return null;
            }
        }

        private static IAssetFilterRule TryGetFilterRule(string ruleName)
        {
            try
            {
                return string.IsNullOrEmpty(ruleName) ? null : BundleCollectorSettingData.GetAssetFilterRuleInstance(ruleName);
            }
            catch (Exception exception)
            {
                LogUtility.Warning("[EditorAssetAddressIndex] 获取过滤规则 '{0}' 实例失败：{1}", ruleName, exception.Message);
                return null;
            }
        }

        private static IAddressRule TryGetAddressRule(string ruleName)
        {
            try
            {
                return string.IsNullOrEmpty(ruleName) ? null : BundleCollectorSettingData.GetAddressRuleInstance(ruleName);
            }
            catch (Exception exception)
            {
                LogUtility.Warning("[EditorAssetAddressIndex] 获取地址规则 '{0}' 实例失败：{1}", ruleName, exception.Message);
                return null;
            }
        }

        #endregion

        #region 测试接缝 [TEST SEAM]

        /// <summary>仅测试用：按包写入覆盖表（包名 → location → guid）；未覆盖的包沿用真实收集器。</summary>
        internal static void Internal_OverrideForTests(string packageName, Dictionary<string, string> locationToGuid)
        {
            if (string.IsNullOrEmpty(packageName) || locationToGuid == null) return;

            var table = new PackageTable();
            foreach (KeyValuePair<string, string> pair in locationToGuid)
            {
                if (string.IsNullOrEmpty(pair.Key) || string.IsNullOrEmpty(pair.Value)) continue;
                table.GuidByLocation[pair.Key] = pair.Value;
                table.LocationByGuid[pair.Value] = pair.Key;
            }
            s_Tables[packageName] = table;
            s_HasTestOverride = true;
        }

        /// <summary>仅测试用：清空全部缓存（含覆盖表），下一次查询按真实收集器重建。</summary>
        internal static void Internal_ResetForTests() => Invalidate();

        /// <summary>仅测试用：当前已缓存的包表数量。</summary>
        internal static int Internal_CachedPackageCount => s_Tables.Count;

        #endregion
    }
}
