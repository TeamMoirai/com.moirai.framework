using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Moirai.Atropos;
using NUnit.Framework;

namespace Service.Kernel
{
    /// <summary>
    /// 程序集边界守卫：运行时程序集不得引用编辑器/测试程序集；编辑器程序集必须仅编 Editor 平台并引用运行时；
    /// 可选包开关必须在 runtime asmdef 的 versionDefines 中声明；Runtime 源码里的 UnityEditor 用法必须受 #if UNITY_EDITOR 保护。
    /// </summary>
    public sealed class AssemblyBoundaryTests
    {
        private static readonly string[] OptionalPackages =
        {
            "com.unity.ugui",
            "com.unity.mathematics",
            "com.unity.nuget.newtonsoft-json",
            "com.unity.textmeshpro",
            "com.unity.timeline",
            "com.cysharp.r3",
            "com.code-philosophy.obfuz",
        };

        [Test]
        public void RuntimeAssembly_DoesNotReferenceEditorOrTestAssemblies()
        {
            Assembly runtimeAssembly = typeof(GameServices).Assembly;
            AssemblyName[] references = runtimeAssembly.GetReferencedAssemblies();
            for (int i = 0; i < references.Length; i++)
            {
                string name = references[i].Name ?? string.Empty;
                Assert.IsFalse(name == "Moirai.Atropos.Editor", $"运行时程序集不得引用编辑器程序集：{name}");
                Assert.IsFalse(
                    name.IndexOf(".Tests.", StringComparison.Ordinal) >= 0
                    || name.EndsWith(".Tests", StringComparison.Ordinal)
                    || name == "Moirai.ExternalHostSample",
                    $"运行时程序集不得引用测试程序集：{name}");
            }
        }

        [Test]
        public void EditorAssembly_IsEditorOnly_AndReferencesRuntimeAssembly()
        {
            string editorAsmdef = ReadPackageFile("Editor/Moirai.Atropos.Editor.asmdef");
            string runtimeGuid = ReadGuid("Runtime/Moirai.Atropos.asmdef.meta");

            Assert.IsTrue(
                Regex.IsMatch(editorAsmdef, "\"includePlatforms\"\\s*:\\s*\\[\\s*\"Editor\"\\s*\\]"),
                "编辑器程序集只能包含 Editor 平台（不得混入 Player 构建）");
            StringAssert.Contains("GUID:" + runtimeGuid, editorAsmdef, "编辑器程序集必须引用运行时程序集");
        }

        [Test]
        public void RuntimeAsmdef_DeclaresVersionDefinesForOptionalPackages()
        {
            string runtimeAsmdef = ReadPackageFile("Runtime/Moirai.Atropos.asmdef");
            for (int i = 0; i < OptionalPackages.Length; i++)
            {
                StringAssert.Contains($"\"{OptionalPackages[i]}\"", runtimeAsmdef,
                    $"可选包 {OptionalPackages[i]} 必须在 Runtime asmdef 的 versionDefines 中声明");
            }
        }

        [Test]
        public void RuntimeSource_UnityEditorUsage_IsGuardedByEditorConditional()
        {
            string runtimeDirectory = Path.Combine(GetPackageRoot(), "Runtime");
            Assert.IsTrue(Directory.Exists(runtimeDirectory), $"Runtime 目录不存在：{runtimeDirectory}");

            string[] files = Directory.GetFiles(runtimeDirectory, "*.cs", SearchOption.AllDirectories);
            Assert.Greater(files.Length, 0, "Runtime 源码目录不得为空");

            for (int i = 0; i < files.Length; i++)
            {
                string content = File.ReadAllText(files[i]);
                if (content.IndexOf("using UnityEditor", StringComparison.Ordinal) < 0) continue;
                StringAssert.Contains("#if UNITY_EDITOR", content,
                    $"Runtime 源码中的 UnityEditor 引用必须受 #if UNITY_EDITOR 保护：{files[i]}");
            }
        }

        private static string GetPackageRoot([CallerFilePath] string path = null)
        {
            return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, "..", "..", "..", ".."));
        }

        private static string ReadPackageFile(string relativePath)
        {
            string fullPath = Path.Combine(GetPackageRoot(), relativePath);
            Assert.IsTrue(File.Exists(fullPath), $"文件不存在：{fullPath}");
            return File.ReadAllText(fullPath);
        }

        private static string ReadGuid(string metaRelativePath)
        {
            string meta = ReadPackageFile(metaRelativePath);
            Match match = Regex.Match(meta, @"guid:\s*([0-9a-fA-F]{32})");
            Assert.IsTrue(match.Success, $"meta 中未找到 guid：{metaRelativePath}");
            return match.Groups[1].Value;
        }
    }
}
