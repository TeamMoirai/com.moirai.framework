using System;
using System.Collections.Generic;
using System.Reflection;

namespace Moirai.Atropos
{
    /// <summary>
    /// 程序集相关的实用函数。
    /// </summary>
    /// <remarks>
    /// 程序集列表不再静态冻结：HybridCLR 热更程序集在运行时加载，静态快照会让后续按名查找永远看不到它们。 <br />
    /// 类型缓存有界且可显式失效；<see cref="GetTypes()"/> 对部分加载失败的程序集做容错，不因一个坏程序集整体崩溃。
    /// </remarks>
    public static class AssemblyUtility
    {
        /// <summary>类型名缓存上限：超出后仍可查询，只是不再记账（避免热更反复加载导致无界增长）。</summary>
        private const int MAX_CACHED_TYPES = 4096;

        private static readonly Dictionary<string, Type> s_CachedTypes = new Dictionary<string, Type>(StringComparer.Ordinal);
        private static readonly object s_Gate = new object();

        /// <summary>
        /// 热更程序集加载完成后调用：清空类型缓存，使下一次 <see cref="GetType(string)"/> 重新枚举已加载程序集。
        /// </summary>
        public static void InvalidateTypeCache()
        {
            lock (s_Gate)
            {
                s_CachedTypes.Clear();
            }
        }

        /// <summary>
        /// 获取已加载的程序集（实时枚举，含热更后加载的程序集）。
        /// </summary>
        /// <returns>已加载的程序集。</returns>
        public static Assembly[] GetAssemblies()
        {
            return AppDomain.CurrentDomain.GetAssemblies();
        }

        /// <summary>
        /// 获取已加载的程序集中的所有类型（单个程序集部分加载失败时保留已成功加载的类型）。
        /// </summary>
        /// <returns>已加载的程序集中的所有类型。</returns>
        [Obsolete("Type scanning is editor/diagnostic only; runtime paths should use ID/factory or SerializeReference.")]
        public static Type[] GetTypes()
        {
            List<Type> results = new List<Type>();
            AppendLoadedTypes(results);
            return results.ToArray();
        }

        /// <summary>
        /// 获取已加载的程序集中的所有类型。
        /// </summary>
        /// <param name="results">已加载的程序集中的所有类型。</param>
        [Obsolete("Type scanning is editor/diagnostic only; runtime paths should use ID/factory or SerializeReference.")]
        public static void GetTypes(List<Type> results)
        {
            if (results == null)
            {
                throw new GameException("Results is invalid.");
            }

            results.Clear();
            AppendLoadedTypes(results);
        }

        /// <summary>
        /// 实时枚举所有程序集的类型，捕获 <see cref="ReflectionTypeLoadException"/> 并使用其中非空的类型。
        /// </summary>
        private static void AppendLoadedTypes(List<Type> results)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    results.AddRange(assembly.GetTypes());
                }
                catch (ReflectionTypeLoadException ex)
                {
                    if (ex.Types == null)
                    {
                        continue;
                    }

                    foreach (Type type in ex.Types)
                    {
                        if (type != null)
                        {
                            results.Add(type);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 获取已加载的程序集中的指定类型（实时枚举 + 有界缓存；热更后请先调用 <see cref="InvalidateTypeCache"/>）。
        /// </summary>
        /// <param name="typeName">要获取的类型名。</param>
        /// <returns>已加载的程序集中的指定类型。</returns>
        public static Type GetType(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
            {
                throw new GameException("Type name is invalid.");
            }

            lock (s_Gate)
            {
                if (s_CachedTypes.TryGetValue(typeName, out Type type))
                {
                    return type;
                }

                type = Type.GetType(typeName);
                if (type == null)
                {
                    foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        type = assembly.GetType(typeName, false);
                        if (type != null)
                        {
                            break;
                        }
                    }
                }

                if (type != null && s_CachedTypes.Count < MAX_CACHED_TYPES)
                {
                    s_CachedTypes.Add(typeName, type);
                }

                return type;
            }
        }

        /// <summary>
        /// 获取指定接口或基类的所有实现类/子类。
        /// </summary>
        /// <param name="typeBase">指定接口或基类类型。</param>
        /// <returns>所有实现类/子类的 Type 列表。</returns>
        [Obsolete("Type scanning is editor/diagnostic only; runtime paths should use ID/factory or SerializeReference.")]
        public static List<Type> GetRuntimeTypes(Type typeBase)
        {
            var types = GetTypes();
            List<Type> results = new List<Type>();
            foreach (var t in types)
            {
                if (t.IsAbstract || // 排除抽象类
                    t.IsInterface || // 虽然 IsAbstract 已经覆盖了接口，但为了追求代码自解释保留
                    t.Assembly.GetName().Name.EndsWith(".Tests") || // 排除测试程序集
                    !typeBase.IsAssignableFrom(t)) // 排除非派生类型
                {
                    continue;
                }

                results.Add(t);
            }

            return results;
        }
    }
}
