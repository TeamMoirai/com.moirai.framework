using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// 类型菜单缓存：按基类全局共享一份（TypeCache 查询、排序、选项数组、索引字典），避免同一基类的每个属性每次绘制重复构建。
    /// </summary>
    internal sealed class ProviderDropdownTypeCache
    {
        private static readonly Dictionary<Type, ProviderDropdownTypeCache> s_Caches =
            new Dictionary<Type, ProviderDropdownTypeCache>();

        static ProviderDropdownTypeCache()
        {
            // 域重载被关闭时静态字段不会自动清理，脚本变更前手动失效
            AssemblyReloadEvents.beforeAssemblyReload += () => s_Caches.Clear();
        }

        internal static ProviderDropdownTypeCache Get(Type baseType)
        {
            if (!s_Caches.TryGetValue(baseType, out var cache))
                s_Caches[baseType] = cache = new ProviderDropdownTypeCache(baseType);
            return cache;
        }

        /// <summary>缓存对应的基类/接口类型（字段声明类型或特性指定的 BaseType）。</summary>
        internal readonly Type BaseType;

        /// <summary>候选实现类型（按名称排序），不含 (None) 项。</summary>
        internal readonly Type[] Types;

        /// <summary>选项内容（含 "(None)" 前缀项；<see cref="ProviderDisplayAttribute.Title"/> 非空时行名替换为 title）。</summary>
        internal readonly GUIContent[] Names;

        /// <summary>每候选类型的 <see cref="ProviderDisplayAttribute.Description"/>（未标注为 null），与 <see cref="Types"/> 对齐。</summary>
        internal readonly string[] Descriptions;

        private readonly Dictionary<string, int> _nameToIndex;
        private readonly Dictionary<Type, int> _typeToIndex;

        private ProviderDropdownTypeCache(Type baseType)
        {
            BaseType = baseType;
            // 候选筛选项走归行判据层的唯一真相，避免下拉与判据两边各写一遍后分叉
            Types = ProviderCatalogIndex.CompiledCandidates(baseType);

            int n = Types.Length;
            Names = new GUIContent[n + 1];
            Descriptions = new string[n];
            Names[0] = new GUIContent("(None)");

            _nameToIndex = new Dictionary<string, int>(n * 2);
            _typeToIndex = new Dictionary<Type, int>(n);

            for (int i = 0; i < n; i++)
            {
                Type t = Types[i];
                int choice = i + 1;
                var display = t.GetCustomAttribute<ProviderDisplayAttribute>();
                Descriptions[i] = display?.Description;
                Names[choice] = new GUIContent(display?.Title ?? t.Name);
                _typeToIndex[t] = choice;
                _nameToIndex[t.FullName] = choice; // 全名：唯一键，不同命名空间的同名类型不冲突
                if (!_nameToIndex.ContainsKey(t.Name))
                    _nameToIndex[t.Name] = choice; // 简单名：仅无冲突时登记，兼容手输的简单类型名
            }
        }

        /// <summary>
        /// 按类型全名或简单名查选项索引（0 = None），O(1)。
        /// </summary>
        internal int IndexOfName(string typeName) =>
            !string.IsNullOrEmpty(typeName) && _nameToIndex.TryGetValue(typeName, out int index) ? index : 0;

        /// <summary>
        /// 按 Type 查选项索引（0 = None），O(1)。
        /// </summary>
        internal int IndexOfType(Type type) =>
            type != null && _typeToIndex.TryGetValue(type, out int index) ? index : 0;
    }
}
