using System;
using System.Collections.Generic;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 泛型访问器缓存：保存显式登记的强类型访问器，运行期不做反射解析。
    /// </summary>
    /// <typeparam name="TSource">源持有方类型。</typeparam>
    /// <typeparam name="TValue">值类型。</typeparam>
    public static class BindingAccessorCache<TSource, TValue>
    {
        private static readonly Dictionary<string, BindingAccessor<TSource, TValue>> s_Cache =
            new Dictionary<string, BindingAccessor<TSource, TValue>>(32, StringComparer.Ordinal);

        /// <summary>
        /// 登记一个强类型访问器；重复登记覆盖旧值。
        /// </summary>
        public static void Register(string propertyName, BindingAccessor<TSource, TValue> accessor)
        {
            if (string.IsNullOrEmpty(propertyName))
            {
                throw new ArgumentException("UIBIND: 访问器属性名不得为空。", nameof(propertyName));
            }

            if (!accessor.IsValid)
            {
                throw new ArgumentException("UIBIND: 访问器读写委托必须齐备。", nameof(accessor));
            }

            s_Cache[propertyName] = accessor;
        }

        /// <summary>
        /// 按属性名取显式登记的访问器；未登记时返回动态绑定不可用。
        /// </summary>
        public static bool TryGet(string propertyName,
            out BindingAccessor<TSource, TValue> accessor, out EUIErrorCode errorCode)
        {
            if (!string.IsNullOrEmpty(propertyName) && s_Cache.TryGetValue(propertyName, out accessor))
            {
                errorCode = EUIErrorCode.None;
                return true;
            }

            accessor = default;
            errorCode = EUIErrorCode.DynamicBindingUnavailable;
            return false;
        }

        /// <summary>
        /// 清空缓存，仅供测试隔离使用。
        /// </summary>
        public static void ResetForTests()
        {
            s_Cache.Clear();
        }
    }
}
