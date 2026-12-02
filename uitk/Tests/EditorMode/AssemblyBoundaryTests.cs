// 反射只用于读取真实程序集引用，验证 UITK 后端的硬依赖边界（不引用 UGUI）。
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Moirai.Atropos.UI.UITK.Tests.EditorMode
{
    public sealed class AssemblyBoundaryTests
    {
        // Unity 2022 / .NET Standard 2.1 BCL 的 ECMA 与 Microsoft 强名称令牌。
        private static readonly HashSet<string> s_SystemPublicKeyTokens =
            new HashSet<string>(System.StringComparer.OrdinalIgnoreCase)
            {
                "b77a5c561934e089",
                "b03f5f7f11d50a3a",
                "cc7b13ffcd2ddd51"
            };

        // UITK 插件允许引用的白名单：系统程序集 + 框架单程序集 Moirai.Atropos + UniTask + UI Toolkit 引擎模块。
        private static readonly HashSet<string> s_AllowedNames =
            new HashSet<string>(System.StringComparer.Ordinal)
            {
                "Moirai.Atropos",
                "UniTask",
                "UnityEngine.CoreModule",
                "UnityEngine.UIElementsModule",
            };

        // 已知系统程序集名单：名称与 BCL 令牌须同时匹配（伪造名称/令牌单擦都拒绝）。
        private static readonly HashSet<string> s_KnownSystemNames =
            new HashSet<string>(System.StringComparer.Ordinal)
            {
                "mscorlib",
                "netstandard",
                "System",
                "System.Core",
                "System.Runtime",
                "System.Runtime.Extensions",
                "System.Collections",
                "System.Linq",
                "System.IO",
                "System.Text.RegularExpressions",
                "System.Threading",
                "System.Threading.Tasks",
                "System.Reflection",
                "System.Globalization",
                "System.ComponentModel",
                "System.ComponentModel.DataAnnotations",
                "System.Numerics",
                "System.Runtime.Serialization",
                "System.Xml",
                "Microsoft.CSharp",
                "Microsoft.Win32.Registry",
            };

        [Test]
        public void UITK_读取程序集引用_仅允许白名单且不含UGUI()
        {
            var references = typeof(Moirai.Atropos.UI.UITK.UITKBackend).Assembly.GetReferencedAssemblies()
                .Select(x => (x.Name, FormatPublicKeyToken(x.GetPublicKeyToken())));

            foreach (var reference in references)
            {
                var allowed = s_SystemPublicKeyTokens.Contains(reference.Item2)
                    || s_AllowedNames.Contains(reference.Item1);
                Assert.IsTrue(allowed,
                    $"Moirai.Atropos.UI.UITK 引用了越界程序集 '{reference.Item1}'（令牌 {reference.Item2 ?? "无"}）：UITK 不得依赖 UGUI 或白名单外程序集。");
            }

            // 计划锚定断言：UITK 不引用 UGUI 程序集。
            var referencedNames = typeof(Moirai.Atropos.UI.UITK.UITKBackend).Assembly.GetReferencedAssemblies()
                .Select(x => x.Name).ToArray();
            Assert.IsFalse(referencedNames.Any(x => x == "UnityEngine.UI"),
                "Moirai.Atropos.UI.UITK 不得引用 UGUI 程序集。");
        }

        [TestCase("mscorlib", "b77a5c561934e089")]
        [TestCase("netstandard", "cc7b13ffcd2ddd51")]
        [TestCase("System.Runtime", "b03f5f7f11d50a3a")]
        public void 边界守卫_系统程序集_允许(string assemblyName, string publicKeyToken)
        {
            Assert.DoesNotThrow(() => AssertReferenceAllowed(assemblyName, publicKeyToken));
        }

        [TestCase("Moirai.Atropos")]
        [TestCase("UniTask")]
        [TestCase("UnityEngine.CoreModule")]
        [TestCase("UnityEngine.UIElementsModule")]
        public void 边界守卫_白名单程序集_允许(string assemblyName)
        {
            Assert.DoesNotThrow(() => AssertReferenceAllowed(assemblyName, null));
        }

        [TestCase("UnityEngine.UI")]
        [TestCase("UnityEngine.IMGUIModule")]
        [TestCase("Moirai.Clotho")]
        [TestCase("UnityEditor")]
        [TestCase("ThirdParty.Presentation")]
        public void 边界守卫_禁止程序集_拒绝(string assemblyName)
        {
            // 即使伪造到合法 BCL 令牌，名称不在白名单内也必须拒绝。
            var ex = Assert.Throws<AssertionException>(() => AssertReferenceAllowed(assemblyName, "b77a5c561934e089"));
            StringAssert.Contains("越界", ex.Message);
        }

        [Test]
        public void 边界守卫_未知系统命名程序集_拒绝()
        {
            var ex = Assert.Throws<AssertionException>(() => AssertReferenceAllowed("System.Impostor", "b03f5f7f11d50a3a"));
            StringAssert.Contains("越界", ex.Message);
        }

        /// <summary>单条引用白名单校验：名称在允许名单，或名称与 BCL 令牌同时命中的已知系统程序集。</summary>
        /// <param name="assemblyName">程序集名。</param>
        /// <param name="publicKeyToken">公钥令牌。</param>
        private static void AssertReferenceAllowed(string assemblyName, string publicKeyToken)
        {
            var allowed = s_AllowedNames.Contains(assemblyName)
                || (s_KnownSystemNames.Contains(assemblyName) && s_SystemPublicKeyTokens.Contains(publicKeyToken));
            Assert.IsTrue(allowed,
                $"Moirai.Atropos.UI.UITK 引用了越界程序集 '{assemblyName}'（令牌 {publicKeyToken ?? "无"}）：UITK 不得依赖 UGUI 或白名单外程序集。");
        }

        /// <summary>格式化公钥令牌为十六进制串；无令牌返回 null。</summary>
        /// <param name="token">令牌字节。</param>
        /// <returns>十六进制串。</returns>
        private static string FormatPublicKeyToken(byte[] token)
        {
            if (token == null || token.Length == 0)
            {
                return null;
            }

            return string.Concat(token.Select(b => b.ToString("x2")));
        }
    }
}
