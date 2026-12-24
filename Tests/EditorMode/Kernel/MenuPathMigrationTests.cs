using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;

namespace Kernel
{
    /// <summary>
    /// 验证 `Tools/Moirai/` 菜单前缀统一迁移到 `Moirai/` 根菜单后，菜单标注不再残留旧前缀且目标入口齐全。
    /// </summary>
    /// <remarks>反射白名单 1（行为契约守卫）：只读取 `MenuItem` 特性标注字符串，不读写字段或调用私有方法。</remarks>
    public class MenuPathMigrationTests
    {
        private static readonly string[] s_expectedMenuPaths =
        {
            "Moirai/Framework Package Manager",
            "Moirai/UI/UI 诊断",
            "Moirai/Serialization/Regenerate Serialization Baseline",
            "Moirai/Save/Save Browser",
            "Moirai/Save/Collect Asset References into Catalog",
            "Moirai/Save/Export Schema Snapshot",
        };

        [Test]
        public void MenuItems_DoNotRetainLegacyToolsMoiraiPrefix_AndExposeExpectedTargets()
        {
            var editorAssembly = Assembly.Load("Moirai.Atropos.Editor");
            Assert.IsNotNull(editorAssembly, "Moirai.Atropos.Editor 程序集应已加载");

            var foundPaths = new HashSet<string>(StringComparer.Ordinal);
            var legacyPaths = new List<string>();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (var type in editorAssembly.GetTypes())
            {
                foreach (object attr in type.GetCustomAttributes(typeof(MenuItem), false))
                {
                    CollectPath(attr, foundPaths, legacyPaths);
                }

                foreach (var method in type.GetMethods(flags))
                {
                    foreach (object attr in method.GetCustomAttributes(typeof(MenuItem), false))
                    {
                        CollectPath(attr, foundPaths, legacyPaths);
                    }
                }
            }

            Assert.IsEmpty(legacyPaths, "旧 Tools/Moirai/ 菜单前缀必须全部迁移到 Moirai/");
            foreach (string expected in s_expectedMenuPaths)
            {
                Assert.IsTrue(foundPaths.Contains(expected), $"缺少迁移后的菜单入口：{expected}");
            }
        }

        private static void CollectPath(object attr, HashSet<string> found, List<string> legacy)
        {
            string path = ((MenuItem)attr).menuItem;
            if (path == null) return;
            found.Add(path);
            if (path.StartsWith("Tools/Moirai/", StringComparison.Ordinal))
                legacy.Add(path);
        }
    }
}
