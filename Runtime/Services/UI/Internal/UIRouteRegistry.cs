using System;
using System.Collections.Generic;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 路由注册表：源生成的路由标识到路由条目的唯一登记处，运行期按标识查类型，不做字符串反射解析。
    /// </summary>
    public static class UIRouteRegistry
    {
        /// <summary>路由标识到条目的表。</summary>
        private static readonly Dictionary<string, UIRouteEntry> s_Entries =
            new Dictionary<string, UIRouteEntry>(64, StringComparer.Ordinal);

        /// <summary>
        /// 登记一条路由；空标识、空窗口类型或重复标识抛出 <see cref="UIException"/>。
        /// </summary>
        /// <param name="routeId">路由标识。</param>
        /// <param name="windowType">路由窗口类型。</param>
        /// <param name="viewModelType">路由 ViewModel 类型；可暂缺。</param>
        /// <param name="argsType">路由参数类型。</param>
        public static void Register(string routeId, Type windowType, Type viewModelType, Type argsType)
        {
            if (string.IsNullOrEmpty(routeId))
            {
                throw new UIException(EUIErrorCode.InvalidRequest, "UIROUTE: 路由标识为空，无法登记。");
            }

            if (windowType == null)
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UIROUTE: 路由 '{routeId}' 的窗口类型为空，无法登记。");
            }

            if (s_Entries.ContainsKey(routeId))
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UIROUTE: 路由 '{routeId}' 已登记，禁止重复登记。");
            }

            s_Entries[routeId] = new UIRouteEntry(routeId, windowType, viewModelType, argsType);
        }

        /// <summary>
        /// 按路由标识解析路由条目。
        /// </summary>
        /// <param name="routeId">路由标识。</param>
        /// <param name="entry">命中的路由条目。</param>
        /// <returns>已登记时为真。</returns>
        public static bool TryResolve(string routeId, out UIRouteEntry entry)
        {
            if (!string.IsNullOrEmpty(routeId) && s_Entries.TryGetValue(routeId, out var found))
            {
                entry = found;
                return true;
            }

            entry = default;
            return false;
        }

        /// <summary>
        /// 清空登记表，仅供测试隔离使用。
        /// </summary>
        public static void ResetForTests()
        {
            s_Entries.Clear();
        }
    }
}
