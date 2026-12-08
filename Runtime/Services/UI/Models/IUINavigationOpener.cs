using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 导航开窗缝：页面导航经此抽象打开/关闭页面窗口；真实实现由服务组合根（Task 8）接线。
    /// </summary>
    public interface IUINavigationOpener
    {
        /// <summary>
        /// 打开一个页面窗口。
        /// </summary>
        /// <typeparam name="TWindow">页面窗口类型。</typeparam>
        /// <typeparam name="TArgs">页面参数类型。</typeparam>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="args">页面参数。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果。</returns>
        UniTask<UIOpenResult> OpenAsync<TWindow, TArgs>(string windowId, TArgs args, CancellationToken ct)
            where TWindow : UIWindow, new();

        /// <summary>
        /// 按路由标识打开页面窗口（动态路由，运行期查 UIRouteRegistry）。
        /// </summary>
        /// <param name="routeId">路由标识。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果。</returns>
        UniTask<UIOpenResult> OpenRouteAsync(string routeId, CancellationToken ct);

        /// <summary>
        /// 按路由标识打开页面窗口并传入强类型参数（运行期仍校验 ArgsType 与 TArgs 一致）。
        /// </summary>
        /// <typeparam name="TArgs">参数类型。</typeparam>
        /// <param name="routeId">路由标识。</param>
        /// <param name="args">页面参数。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果。</returns>
        /// <remarks>
        /// 默认实现降级为无参路由打开：老实现者未覆盖 typed 缝时参数被忽略但导航仍可用；
        /// 完整实现者应覆写本方法以透传参数并由 UIOpenCoordinator 校验 ArgsType。
        /// </remarks>
        UniTask<UIOpenResult> OpenRouteAsync<TArgs>(string routeId, TArgs args, CancellationToken ct)
            where TArgs : IUIParameterSet
            => OpenRouteAsync(routeId, ct);

        /// <summary>
        /// 关闭一个页面窗口。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>关闭成功时为真。</returns>
        UniTask<bool> CloseAsync(UIWindowHandle handle, CancellationToken ct);
    }
}
