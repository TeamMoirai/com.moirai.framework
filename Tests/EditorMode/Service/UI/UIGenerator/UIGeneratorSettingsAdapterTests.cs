using System;
using Moirai.Atropos.UI.Editor.UIGenerator;
using NUnit.Framework;

namespace Moirai.Atropos.UI.Tests.EditorMode.UIGenerator
{
    /// <summary>
    /// 生成设置解析：按 Prefab 路径命中 UIScriptGenerateConfigs，取命名空间与输出目录。
    /// </summary>
    /// <remarks>
    /// 期望值取自当前工程设置里的同一条配置（最长前缀命中），不在用例里钉死宿主目录：
    /// 宿主迁移目录后这里不该跟着改；被判的是「命中哪一条、取哪几个字段」。
    /// </remarks>
    public sealed class UIGeneratorSettingsAdapterTests
    {
        [Test]
        public void Resolve_命中配置_返回命名空间与输出目录()
        {
            AssertResolvesToMatchedEntry("Assets/AssetRaw/Default/UI/Window/2_Popup/ConfirmDialog.prefab");
            AssertResolvesToMatchedEntry("Assets/Resources/UI/Window/Hud.prefab");
        }

        [Test]
        public void Resolve_未命中或非资产路径_输出目录为空()
        {
            Assert.IsEmpty(UIGeneratorSettingsAdapter.Resolve("Packages/com/x/Prefab.prefab").OutputDirectory);
            Assert.IsEmpty(UIGeneratorSettingsAdapter.Resolve(string.Empty).OutputDirectory);
        }

        private static void AssertResolvesToMatchedEntry(string assetPath)
        {
            UIScriptGenerateData expected = MatchedEntry(assetPath);
            Assert.IsNotNull(expected, "前提：工程设置须有覆盖该 Prefab 的生成配置：" + assetPath);

            UIGenerationContext context = UIGeneratorSettingsAdapter.Resolve(assetPath);

            Assert.IsNotEmpty(context.OutputDirectory, "命中配置必须给出输出目录：" + assetPath);
            Assert.AreEqual(expected.NameSpace ?? string.Empty, context.Namespace, "命名空间须取命中配置：" + assetPath);
            Assert.AreEqual(Normalize(expected.GenerateHolderCodePath), context.OutputDirectory, "输出目录须取命中配置：" + assetPath);
            Assert.AreEqual(expected.FromResources, context.FromResources, "资源档标记须取命中配置：" + assetPath);
        }

        /// <summary>
        /// 按适配器同款规则（路径前缀 + 最长优先）取期望条目。
        /// </summary>
        private static UIScriptGenerateData MatchedEntry(string assetPath)
        {
            var configs = UIBindGeneratorSettings.UIScriptGenerateConfigs;
            if (configs == null || configs.Count == 0) return null;

            string normalized = assetPath.Replace('\\', '/');
            UIScriptGenerateData best = null;
            int bestLength = -1;
            for (int i = 0; i < configs.Count; i++)
            {
                UIScriptGenerateData config = configs[i];
                if (config == null || string.IsNullOrEmpty(config.UIPrefabRootPath)) continue;

                string root = config.UIPrefabRootPath.Replace('\\', '/').TrimEnd('/');
                if (normalized.StartsWith(root, StringComparison.OrdinalIgnoreCase) && root.Length > bestLength)
                {
                    best = config;
                    bestLength = root.Length;
                }
            }

            return best;
        }

        private static string Normalize(string directory) => (directory ?? string.Empty).Replace('\\', '/').TrimEnd('/');
    }
}