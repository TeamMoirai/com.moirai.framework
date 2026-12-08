using System;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 保存一条源生成路由：路由标识、窗口类型、ViewModel 类型与参数类型。
    /// </summary>
    public readonly struct UIRouteEntry
    {
        /// <summary>获取路由标识。</summary>
        public string RouteId { get; }

        /// <summary>获取路由窗口类型。</summary>
        public Type WindowType { get; }

        /// <summary>获取路由 ViewModel 类型；未绑定时为 <c>null</c>。</summary>
        public Type ViewModelType { get; }

        /// <summary>获取路由参数类型。</summary>
        public Type ArgsType { get; }

        /// <summary>
        /// 构造路由条目。
        /// </summary>
        /// <param name="routeId">路由标识。</param>
        /// <param name="windowType">路由窗口类型。</param>
        /// <param name="viewModelType">路由 ViewModel 类型。</param>
        /// <param name="argsType">路由参数类型。</param>
        public UIRouteEntry(string routeId, Type windowType, Type viewModelType, Type argsType)
        {
            RouteId = routeId;
            WindowType = windowType;
            ViewModelType = viewModelType;
            ArgsType = argsType;
        }
    }
}
