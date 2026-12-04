using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Moirai.Atropos;
using NUnit.Framework;
using UnityEditor.PackageManager;

namespace Kernel
{
    /// <summary>
    /// 异步关闭纪律守卫（方案 W4.5）：持有 CTS/后台任务字段的服务必须实现 <see cref="IAsyncShutdownService"/>；运行时源码不得出现 <c>async void</c>。
    /// </summary>
    /// <remarks>
    /// 反射面按字段类型白名单判定（<c>CancellationTokenSource</c> / <c>UniTask</c> / <c>Task</c> / <c>Timer</c> 及其泛型）； <br />
    /// <c>AsyncShutdownCoordinator</c> 字段不计入——它本身就是异步关闭的实现载体，持有者必然已实现接口。 <br />
    /// 源码扫描只查包内 <c>Runtime/</c>（Editor 窗口的事件回调式 <c>async void</c> 不在本守卫范围）。
    /// </remarks>
    public class AsyncShutdownContractTests
    {
        [Test]
        public void ServicesHoldingAsyncResources_ImplementAsyncShutdown()
        {
            Type[] candidates = FindConcreteServiceBaseTypes(typeof(ServiceBase).Assembly);
            Assert.IsNotEmpty(candidates, "扫描不到 ServiceBase 派生，守卫在空转");

            var offenders = new List<string>();
            int scanned = 0;

            for (int i = 0; i < candidates.Length; i++)
            {
                if (HoldsAsyncResourceField(candidates[i]))
                {
                    scanned++;
                    if (!typeof(IAsyncShutdownService).IsAssignableFrom(candidates[i]))
                    {
                        offenders.Add(candidates[i].FullName);
                    }
                }
            }

            Assert.IsTrue(scanned > 0, "没有命中任何持有异步资源的服务，守卫判据可能失效");
            Assert.IsEmpty(offenders,
                "以下服务持有 CancellationTokenSource/Task/Timer 字段但未实现 IAsyncShutdownService（方案 W4.5）：" +
                string.Join("; ", offenders));
        }

        [Test]
        public void RuntimeSources_ContainNoAsyncVoidMethods()
        {
            string root = ResolvePackageRoot();
            string runtimeRoot = Path.Combine(root, "Runtime");
            Assert.IsTrue(Directory.Exists(runtimeRoot), "取不到 Runtime 目录，async void 守卫空转：" + runtimeRoot);

            var offenders = new List<string>();
            string[] files = Directory.GetFiles(runtimeRoot, "*.cs", SearchOption.AllDirectories);

            for (int i = 0; i < files.Length; i++)
            {
                string[] lines = File.ReadAllLines(files[i]);
                for (int j = 0; j < lines.Length; j++)
                {
                    string line = lines[j];
                    int index = line.IndexOf("async void", StringComparison.Ordinal);
                    if (index < 0) continue;

                    // 行内注释不算违规（守卫自身文档里就会提到这个词）
                    int commentIndex = line.IndexOf("//", StringComparison.Ordinal);
                    if (commentIndex >= 0 && commentIndex < index) continue;

                    offenders.Add($"{files[i].Substring(root.Length + 1)}({j + 1}): {line.Trim()}");
                }
            }

            Assert.IsEmpty(offenders,
                "Runtime 内不得出现 async void（方案 W4.5：异常无人观察、续体不可等待）。改用 UniTask.Void 或 async UniTask：" +
                Environment.NewLine + string.Join(Environment.NewLine, offenders));
        }

        private static Type[] FindConcreteServiceBaseTypes(Assembly assembly)
        {
            return assembly.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && typeof(ServiceBase).IsAssignableFrom(t))
                .ToArray();
        }

        private static bool HoldsAsyncResourceField(Type serviceType)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            for (Type? t = serviceType; t != null && t != typeof(object); t = t.BaseType)
            {
                // 到服务基座为止：基座自身的字段（状态机等）不算服务私有实现
                if (t == typeof(ServiceBase) || t == typeof(HandlerBase)) break;

                FieldInfo[] fields = t.GetFields(flags);
                for (int i = 0; i < fields.Length; i++)
                {
                    if (IsAsyncResourceType(fields[i].FieldType))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsAsyncResourceType(Type fieldType)
        {
            if (fieldType == typeof(CancellationTokenSource) ||
                fieldType == typeof(Timer) ||
                fieldType == typeof(Task) ||
                fieldType == typeof(Cysharp.Threading.Tasks.UniTask))
            {
                return true;
            }

            if (fieldType.IsGenericType)
            {
                Type definition = fieldType.GetGenericTypeDefinition();
                return definition == typeof(Task<>) || definition == typeof(Cysharp.Threading.Tasks.UniTask<>);
            }

            return false;
        }

        private static string ResolvePackageRoot()
        {
            PackageInfo package = PackageInfo.FindForAssembly(typeof(ServiceBase).Assembly);
            Assert.IsNotNull(package, "无法定位 Moirai.Atropos 所属包，异步关闭守卫无法解析源文件路径。");
            return package.resolvedPath;
        }
    }
}
