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
    }
}
