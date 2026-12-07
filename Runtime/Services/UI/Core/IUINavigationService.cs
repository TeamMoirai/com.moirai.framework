using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 页面导航契约：Push/Replace/Back/Reset 四类操作，全部带代次取消。
    /// </summary>
    /// <remarks>
    /// UniTask 签名要求本接口与实现同处 Core（Contracts 边界守卫只允许系统程序集）。
    /// </remarks>
    public interface IUINavigationService
    {
        /// <summary>
        /// 推入一个新页面：当前历史保留，新页面成为栈顶。
        /// </summary>
        /// <typeparam name="TWindow">页面窗口类型。</typeparam>
        /// <typeparam name="TArgs">页面参数类型。</typeparam>
        /// <param name="args">页面参数。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>导航结果。</returns>
        UniTask<UINavigationResult> PushAsync<TWindow, TArgs>(TArgs args, CancellationToken ct)
            where TWindow : UIWindow, new();

        /// <summary>
        /// 推入一个新页面：按路由标识动态导航（UIRouteRegistry 查表）。
        /// </summary>
        /// <param name="routeId">路由标识。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>导航结果。</returns>
        UniTask<UINavigationResult> PushAsync(string routeId, CancellationToken ct);

        /// <summary>
        /// 推入一个新页面：按路由标识动态导航并传入强类型参数。
        /// </summary>
        /// <typeparam name="TArgs">参数类型。</typeparam>
        /// <param name="routeId">路由标识。</param>
        /// <param name="args">页面参数。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>导航结果。</returns>
        /// <remarks>
        /// 默认实现为显式失败：老实现者未覆盖 typed 路由时，返回 OpenFailed 而非静默丢弃参数，
        /// 保证源码兼容（不破坏既有 IUINavigationService 实现者）。完整实现者应覆写本方法。
        /// </remarks>
        UniTask<UINavigationResult> PushAsync<TArgs>(string routeId, TArgs args, CancellationToken ct)
            where TArgs : IUIParameterSet
            => UniTask.FromResult(new UINavigationResult(EUINavigationStatus.OpenFailed, null));

        /// <summary>
        /// 替换栈顶页面：关闭当前页并打开新页面，历史深度不变。
        /// </summary>
        /// <typeparam name="TWindow">页面窗口类型。</typeparam>
        /// <typeparam name="TArgs">页面参数类型。</typeparam>
        /// <param name="args">页面参数。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>导航结果。</returns>
        UniTask<UINavigationResult> ReplaceAsync<TWindow, TArgs>(TArgs args, CancellationToken ct)
            where TWindow : UIWindow, new();

        /// <summary>
        /// 返回上一页：关闭栈顶页面并弹出历史。
        /// </summary>
        /// <param name="ct">取消令牌。</param>
        /// <returns>导航结果；成功时窗口为回到的上一页。</returns>
        UniTask<UINavigationResult> BackAsync(CancellationToken ct);

        /// <summary>
        /// 重置到根页面：按序关闭全部页面后打开新根页。
        /// </summary>
        /// <typeparam name="TWindow">根页面窗口类型。</typeparam>
        /// <typeparam name="TArgs">页面参数类型。</typeparam>
        /// <param name="args">页面参数。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>导航结果。</returns>
        UniTask<UINavigationResult> ResetAsync<TWindow, TArgs>(TArgs args, CancellationToken ct)
            where TWindow : UIWindow, new();
    }
}
