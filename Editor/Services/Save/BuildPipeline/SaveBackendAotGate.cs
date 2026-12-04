using System;
using System.Collections.Generic;

namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 存档后端 AOT 判定（方案 W6.3/D2）：热更程序集内的存档序列化器实现一律阻断。
    /// </summary>
    /// <remarks>
    /// 原理：存档读写在 AOT 侧管线进行，热更程序集内的实现只有在热更域加载后才存在—— <br />
    /// [RegisterSerializer] 的模块初始化器也随实现类型落在热更 DLL 里，救不了 AOT 侧读档。 <br />
    /// 两条出路：①把实现移入 AOT 程序集；②在 AOT 侧显式工厂注册（AOT 代码调用 <c>SaveSerializerRegistry.Register(backendId, factory)</c>，
    /// 工厂闭包引用热更域类型，热更加载后才实例化）——后者即「经过验证的显式热更工厂注册」。
    /// </remarks>
    public static class SaveBackendAotGate
    {
        /// <summary>
        /// 找出位于热更程序集内的序列化器实现（阻断级）。
        /// </summary>
        /// <param name="serializerTypes">序列化器实现类型集合（[RegisterSerializer] 声明面 + settings 引用面）。</param>
        /// <param name="hotUpdateAssemblies">HybridCLR 热更程序集短名集合（未装 HybridCLR 时传空——全部豁免）。</param>
        /// <returns>违规描述（可读）。</returns>
        public static IReadOnlyList<string> FindHotUpdateViolations(
            IEnumerable<Type> serializerTypes, IEnumerable<string> hotUpdateAssemblies)
        {
            var violations = new List<string>();
            if (serializerTypes == null || hotUpdateAssemblies == null)
            {
                return violations;
            }

            var hotAssemblies = new HashSet<string>(hotUpdateAssemblies, StringComparer.Ordinal);
            if (hotAssemblies.Count == 0)
            {
                return violations;
            }

            foreach (Type type in serializerTypes)
            {
                if (type == null || type.IsAbstract)
                {
                    continue;
                }

                string assemblyName = type.Assembly.GetName().Name;
                if (!hotAssemblies.Contains(assemblyName))
                {
                    continue;
                }

                violations.Add(string.Format(
                    "Save serializer '{0}' lives in hot-update assembly '{1}'; the AOT-side save pipeline cannot resolve it " +
                    "before the hot-update domain loads. Move it to an AOT assembly, or register an explicit factory in AOT code " +
                    "(SaveSerializerRegistry.Register(backendId, factory)).",
                    type.FullName, assemblyName));
            }

            return violations;
        }
    }
}
