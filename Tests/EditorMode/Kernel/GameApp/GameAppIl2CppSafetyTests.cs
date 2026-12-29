using NUnit.Framework;
using Unity.IL2CPP.CompilerServices;
using App = Moirai.Atropos.GameApp;
using Moirai.Atropos;

namespace Kernel.GameApp
{
    /// <summary>
    /// 验证运行期程序集与类型默认保留 IL2CPP 空引用与数组越界检查，避免原生越界破坏 C# 故障隔离边界。
    /// </summary>
    /// <remarks>反射白名单 1（行为契约守卫）：只读取成员标注（<see cref="Il2CppSetOptionAttribute"/>），不读写字段或属性。</remarks>
    public class GameAppIl2CppSafetyTests
    {
        [Test]
        public void RuntimeAssemblyAndTypes_DoNotDisableNullOrBoundsChecks()
        {
            var assembly = typeof(App).Assembly;
            AssertNoDisabledSafetyChecks(assembly.GetCustomAttributes(typeof(Il2CppSetOptionAttribute), false), assembly.FullName);

            foreach (var type in assembly.GetTypes())
            {
                AssertNoDisabledSafetyChecks(type.GetCustomAttributes(typeof(Il2CppSetOptionAttribute), false), type.FullName);
            }
        }

        private static void AssertNoDisabledSafetyChecks(object[] attributes, string owner)
        {
            foreach (object item in attributes)
            {
                var attribute = (Il2CppSetOptionAttribute)item;
                bool safetyOption = attribute.Option == Option.NullChecks || attribute.Option == Option.ArrayBoundsChecks;
                if (safetyOption && Equals(attribute.Value, false))
                    Assert.Fail($"宿主 '{owner}' 关闭了 IL2CPP 安全检查（{attribute.Option}）。");
            }
        }
    }
}
