using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// UI 服务契约：实例化服务，负责开窗、关窗、查询、模态与系统返回。
    /// </summary>
    /// <remarks>
    /// UniTask 签名要求本接口与实现同处 Core（Contracts 边界守卫只允许系统程序集）；
    /// 真实组合根为 <c>Moirai.Atropos.UI.Runtime.UIService</c>。
    /// </remarks>
    public interface IUIService
    {
        /// <summary>异步开窗：按类型化窗口与参数打开。</summary>
        /// <typeparam name="TWindow">窗口类型。</typeparam>
        /// <typeparam name="TArgs">参数类型。</typeparam>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="args">开窗参数。</param>
        /// <param name="options">开窗选项。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果；失败不抛异常。</returns>
        UniTask<UIOpenResult> OpenAsync<TWindow, TArgs>(string windowId, TArgs args, UIOpenOptions options = default,
            CancellationToken ct = default) where TWindow : UIWindow, new();

        /// <summary>异步开窗：按强类型请求打开动态路由。</summary>
        /// <typeparam name="TArgs">开窗参数类型。</typeparam>
        /// <param name="request">开窗请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果；失败不抛异常。</returns>
        UniTask<UIOpenResult> OpenAsync<TArgs>(UIOpenRequest<TArgs> request, CancellationToken ct = default)
            where TArgs : IUIParameterSet;

        /// <summary>同步开窗：要求后端同步完成装载，返回有效句柄。</summary>
        /// <typeparam name="TWindow">窗口类型。</typeparam>
        /// <typeparam name="TArgs">参数类型。</typeparam>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="args">开窗参数。</param>
        /// <param name="options">开窗选项。</param>
        /// <returns>窗口句柄；失败为无效句柄。</returns>
        UIWindowHandle ShowUISync<TWindow, TArgs>(string windowId, in TArgs args, UIOpenOptions options = default)
            where TWindow : UIWindow, new();

        /// <summary>异步关窗。</summary>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="options">关窗选项。</param>
        /// <param name="ct">取消令牌。</param>
        UniTask CloseAsync(UIWindowHandle handle, UICloseOptions options = default, CancellationToken ct = default);

        /// <summary>同步关窗：要求关窗路径同步完成。</summary>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="options">关窗选项。</param>
        void CloseUISync(UIWindowHandle handle, UICloseOptions options = default);

        /// <summary>按窗口标识取栈内窗口。</summary>
        /// <param name="windowId">窗口标识。</param>
        /// <returns>命中的窗口；未命中为 <c>null</c>。</returns>
        UIWindow GetWindow(string windowId);

        /// <summary>查询窗口是否在栈内。</summary>
        /// <param name="windowId">窗口标识。</param>
        /// <returns>在栈内为真。</returns>
        bool HasWindow(string windowId);

        /// <summary>取栈顶窗口。</summary>
        /// <returns>栈顶窗口；空栈为 <c>null</c>。</returns>
        UIWindow GetTopWindow();

        /// <summary>取当前最上层模态窗口；无模态为 <c>null</c>。</summary>
        UIWindow CurrentModal { get; }

        /// <summary>处理系统返回：优先关闭非路由模态窗，其次回退页面。</summary>
        /// <returns>已处理为真，无可处理为假。</returns>
        bool HandleSystemBack();

        /// <summary>获取 UI 诊断快照。</summary>
        UIDiagnostics Diagnostics { get; }
    }
}
