using System;
using System.Reflection;
using System.Reflection.Emit;
using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.Utility
{
    /// <summary>
    /// 程序集实时枚举测试：热更程序集加载后，缓存失效前后行为必须有明确断言。
    /// </summary>
    public class AssemblyUtilityHotUpdateTests
    {
        [Test]
        public void GetType_AfterDynamicAssemblyLoad_InvalidatedCacheFindsType()
        {
            // 动态程序集无法卸载：每次运行取唯一名字，避免测试重复执行时前置条件被上一次残留污染
            string typeName = StringUtility.Format("Moirai.Atropos.HotUpdateTests.DynamicStub_{0}",
                Guid.NewGuid().ToString("N"));
            Assert.IsNull(AssemblyUtility.GetType(typeName), "前置：动态类型尚未加载");

            AssemblyBuilder builder = AppDomain.CurrentDomain.DefineDynamicAssembly(
                new AssemblyName(StringUtility.Format("Moirai.HotUpdateTests.Dynamic_{0}", Guid.NewGuid().ToString("N"))),
                AssemblyBuilderAccess.Run);
            ModuleBuilder module = builder.DefineDynamicModule("Main");
            TypeBuilder type = module.DefineType(typeName, TypeAttributes.Public);
            type.CreateType();

            AssemblyUtility.InvalidateTypeCache();

            Assert.IsNotNull(AssemblyUtility.GetType(typeName),
                "缓存失效后应实时枚举到新加载程序集中的类型");
        }

        [Test]
        public void TypeScanningMethods_AreMarkedObsolete()
        {
            Assert.IsNotNull(typeof(AssemblyUtility).GetMethod(nameof(AssemblyUtility.GetTypes), Type.EmptyTypes)
                    ?.GetCustomAttribute<ObsoleteAttribute>(),
                "GetTypes 是扫描路径，应标记 Obsolete 收口到编辑器/诊断");
            Assert.IsNotNull(typeof(AssemblyUtility).GetMethod(nameof(AssemblyUtility.GetRuntimeTypes))
                    ?.GetCustomAttribute<ObsoleteAttribute>(),
                "GetRuntimeTypes 是扫描路径，应标记 Obsolete");
        }
    }
}
