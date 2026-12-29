using System.IO;
using System.Text.RegularExpressions;
using Moirai.Atropos;
using Moirai.Atropos.Asset;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Kernel
{
    /// <summary>
    /// 模板与公开编辑态入口回归：<see cref="AssetAccess"/> 在无服务世界的编辑态也能直读，
    /// 且随包模板不得再引用已 internal 的静态门面（避免再走友元放行）。
    /// </summary>
    public class TemplateAccessGuardTests
    {
        [Test]
        public void AssetAccess_InEditModeWithoutWorld_LoadsByPath_AndMissReturnsFalse()
        {
            GameServices.Shutdown();
            string[] guids = AssetDatabase.FindAssets("AssetAccess t:Script");
            Assert.IsNotEmpty(guids, "应能找到 AssetAccess 源文件");

            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            Assert.IsTrue(AssetAccess.TryLoad<MonoScript>(path, out MonoScript script), "无服务世界时编辑态应直读资源");
            Assert.IsNotNull(script);
            Assert.IsFalse(AssetAccess.TryLoad("Assets/__moirai_missing_asset__.asset", out TextAsset missing), "不存在的路径应返回 false");
            Assert.IsNull(missing);
            Assert.IsTrue(AssetAccess.TryLoad(path, typeof(MonoScript), out UnityEngine.Object loaded), "非泛型类型重载应直读成功");
            Assert.IsInstanceOf<MonoScript>(loaded);
        }

        [Test]
        public void ShippedTemplates_DoNotReferenceInternalStaticFacades()
        {
            string root = Path.Combine(
                UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TemplateAccessGuardTests).Assembly).resolvedPath,
                "Templates~");
            Assert.IsTrue(Directory.Exists(root), "模板目录应存在：" + root);

            string[] forbidden =
            {
                "AssetService.", "UIService.", "AudioService.", "LocalizationService.",
                "TimerService.", "ObjectPoolService.", "InputService.", "SaveService.",
                "ConfigTableService.", "SceneService.", "ProcedureService.", "DebuggerService.",
            };
            Regex comment = new Regex(@"//.*$", RegexOptions.Compiled);
            string[] files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories);
            Assert.IsNotEmpty(files, "模板目录应包含 C# 源文件");

            foreach (string file in files)
            {
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string code = comment.Replace(lines[i], string.Empty);
                    for (int f = 0; f < forbidden.Length; f++)
                    {
                        Assert.IsFalse(code.Contains(forbidden[f]),
                            $"模板 {file}:{i + 1} 仍引用内部静态门面 '{forbidden[f]}'，请改用 GameApp/AssetAccess 公开入口");
                    }
                }
            }
        }
    }
}
