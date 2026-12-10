using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Support
{
    /// <summary>
    /// 测试约定守卫：拦下本栈根本无法作为判据的异步用例写法。
    /// </summary>
    /// <remarks>
    /// UTF 1.1.33 的 NUnit 3.5（unity-custom）不等待返回 <see cref="Task"/> 的测试方法——<c>TestMethodCommand.RunTestMethod</c> 只调同步路径，
    /// 这类用例在返回值校验期即判红（"Method has non-void return value, but no result is expected"）；<c>async void</c> 则立即返回，断言永不成判据。
    /// 两种写法编译器都不拦，只能在测试运行期扫程序集报出。异步用例统一写 <c>[UnityTest]</c> + <c>AsyncTestSupport.WaitForTask</c>。
    /// </remarks>
    public class AsyncTestContractTests
    {
        /// <summary>
        /// 所有测试程序集里带 <c>[Test]</c>/<c>[TestCase]</c> 的方法都不得返回 Task/ValueTask，也不得是 async void。
        /// </summary>
        [Test]
        public void TestMethods_MustNotReturnTaskOrBeAsyncVoid()
        {
            var offenders = new List<string>();

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string assemblyName = SafeGetName(assembly);
                if (assemblyName == null
                    || !assemblyName.StartsWith("Moirai.", StringComparison.Ordinal)
                    || assemblyName.IndexOf("Tests", StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                foreach (Type type in GetLoadableTypes(assembly))
                {
                    if (type == null || !type.IsClass || type.IsAbstract)
                    {
                        continue;
                    }

                    foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    {
                        if (method.IsAbstract || method.IsGenericMethodDefinition)
                        {
                            continue;
                        }

                        bool isTestCase = method.IsDefined(typeof(TestAttribute), true)
                                          || method.IsDefined(typeof(TestCaseAttribute), true);
                        if (!isTestCase || method.IsDefined(typeof(UnityTestAttribute), true))
                        {
                            continue;
                        }

                        bool returnsTask = typeof(Task).IsAssignableFrom(method.ReturnType);
                        bool isAsyncVoid = method.ReturnType == typeof(void)
                                           && method.IsDefined(typeof(System.Runtime.CompilerServices.AsyncStateMachineAttribute), false);
                        if (returnsTask || isAsyncVoid)
                        {
                            offenders.Add(type.FullName + "." + method.Name + " -> " + method.ReturnType.Name);
                        }
                    }
                }
            }

            CollectionAssert.IsEmpty(offenders,
                "异步用例须写成 [UnityTest] + AsyncTestSupport.WaitForTask：本栈 NUnit 3.5 不等待 Task 返回值，async void 则断言永不成判据。违规方法："
                + string.Join("; ", offenders));
        }

        private static string SafeGetName(Assembly assembly)
        {
            try
            {
                return assembly.GetName().Name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                var loadable = new List<Type>();
                foreach (Type type in exception.Types)
                {
                    if (type != null)
                    {
                        loadable.Add(type);
                    }
                }

                return loadable;
            }
        }
    }
}
