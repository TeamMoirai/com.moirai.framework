using System;
using System.Collections.Generic;
using Moirai.Atropos.UI.Controls;

namespace Moirai.Atropos.UI.Editor.UIGenerator
{
    /// <summary>
    /// 组件类型 → 控件契约类型：按类型关系判定，不按类型名硬编码。
    /// </summary>
    /// <remarks>
    /// 判定顺序：<br />
    /// 1. 组件类型自身（含基类）实现了契约接口（<see cref="ITextView"/> 等）时直接返回该接口；<br />
    /// 2. 引擎/第三方组件无法实现框架接口（如 <c>UnityEngine.UI.Text</c>），经适配器映射取适配器类型，
    ///    再按适配器实现的契约接口反推；<br />
    /// 3. 均未命中返回 <c>null</c>（只生成原始字段，不生成契约成员）。
    /// </remarks>
    public static class UIBinderContractResolver
    {
        private static readonly Type[] s_ContractTypes =
        {
            typeof(ITextView),
            typeof(IButtonView),
            typeof(IInputView),
            typeof(IImageView),
            typeof(IListView),
        };

        private static readonly Dictionary<string, Type> s_TypeCache = new Dictionary<string, Type>(StringComparer.Ordinal);

        /// <summary>
        /// 解析组件对应的控件契约类型。
        /// </summary>
        /// <param name="componentType">组件类型（数组按元素类型解析）。</param>
        /// <returns>契约类型；未识别为 <c>null</c>。</returns>
        public static Type Resolve(Type componentType)
        {
            if (componentType == null)
            {
                return null;
            }

            if (componentType.IsArray)
            {
                componentType = componentType.GetElementType();
                if (componentType == null)
                {
                    return null;
                }
            }

            var direct = FindContract(componentType);
            if (direct != null)
            {
                return direct;
            }

            var adapterName = ResolveAdapterTypeName(componentType);
            if (string.IsNullOrEmpty(adapterName))
            {
                return null;
            }

            var adapterType = FindType(adapterName);
            return adapterType == null ? null : FindContract(adapterType);
        }

        /// <summary>
        /// 在给定类型（含其实现的接口与基类）上查找匹配的契约接口。
        /// </summary>
        /// <param name="type">待判定类型。</param>
        /// <returns>契约接口；未实现返回 <c>null</c>。</returns>
        private static Type FindContract(Type type)
        {
            for (var i = 0; i < s_ContractTypes.Length; i++)
            {
                if (s_ContractTypes[i].IsAssignableFrom(type))
                {
                    return s_ContractTypes[i];
                }
            }

            return null;
        }

        /// <summary>
        /// 按组件类型名取已配置的适配器类型全名；读取设置失败时返回 <c>null</c>。
        /// </summary>
        /// <param name="componentType">组件类型。</param>
        /// <returns>适配器类型全名；未配置返回 <c>null</c>。</returns>
        private static string ResolveAdapterTypeName(Type componentType)
        {
            IReadOnlyDictionary<string, string> adapters;
            try
            {
                adapters = UIBinderAdapterCatalog.Resolve();
            }
            catch (Exception)
            {
                return null;
            }

            if (adapters == null || !adapters.TryGetValue(componentType.Name, out var adapter))
            {
                return null;
            }

            return adapter;
        }

        /// <summary>
        /// 按全名在当前已加载程序集中查找类型；结果按全名缓存。
        /// </summary>
        /// <param name="fullName">类型全名。</param>
        /// <returns>类型；未找到返回 <c>null</c>。</returns>
        private static Type FindType(string fullName)
        {
            if (s_TypeCache.TryGetValue(fullName, out var cached))
            {
                return cached;
            }

            Type found = null;
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (var i = 0; i < assemblies.Length; i++)
            {
                found = assemblies[i].GetType(fullName, false);
                if (found != null)
                {
                    break;
                }
            }

            s_TypeCache[fullName] = found;
            return found;
        }
    }
}
