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
    /// 真实组合根为 <c>Moirai.Atropos.UI.Runtime.DefaultUIHandler</c>，静态门面为 <c>Moirai.Atropos.UI.UIService</c>。
    /// </remarks>
    public interface IUIService
    {
        /// <summary>
        /// 异步开窗：按类型化窗口与参数打开。
        /// </summary>
        /// <typeparam name="TWindow">窗口类型。</typeparam>
        /// <typeparam name="TArgs">参数类型。</typeparam>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="args">开窗参数。</param>
        /// <param name="options">开窗选项。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果；失败不抛异常。</returns>
        UniTask<UIOpenResult> OpenAsync<TWindow, TArgs>(string windowId, TArgs args, UIOpenOptions options = default,
            CancellationToken ct = default) where TWindow : UIWindow, new();

        /// <summary>
        /// 异步开窗：按强类型请求打开动态路由。
        /// </summary>
        /// <typeparam name="TArgs">开窗参数类型。</typeparam>
        /// <param name="request">开窗请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果；失败不抛异常。</returns>
        UniTask<UIOpenResult> OpenAsync<TArgs>(UIOpenRequest<TArgs> request, CancellationToken ct = default)
            where TArgs : IUIParameterSet;

        /// <summary>
        /// 异步关窗。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="options">关窗选项。</param>
        /// <param name="ct">取消令牌。</param>
        UniTask CloseAsync(UIWindowHandle handle, UICloseOptions options = default, CancellationToken ct = default);

        /// <summary>
        /// 按窗口标识取栈内窗口。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <returns>命中的窗口；未命中为 <c>null</c>。</returns>
        UIWindow GetWindow(string windowId);

        /// <summary>
        /// 查询窗口是否在栈内。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <returns>在栈内为真。</returns>
        bool HasWindow(string windowId);

        /// <summary>
        /// 取栈顶窗口。
        /// </summary>
        /// <returns>栈顶窗口；空栈为 <c>null</c>。</returns>
        UIWindow GetTopWindow();

        /// <summary>取当前最上层模态窗口；无模态为 <c>null</c>。</summary>
        UIWindow CurrentModal { get; }

        /// <summary>取首个 UGUI 后端宿主的 UI 相机；无 UGUI 后端或宿主未初始化为 <c>null</c>。</summary>
        UnityEngine.Camera UICamera { get; }

        /// <summary>
        /// 处理系统返回：优先关闭非路由模态窗，其次回退页面。
        /// </summary>
        /// <returns>已处理为真，无可处理为假。</returns>
        bool HandleSystemBack();

        /// <summary>
        /// 指定 UI 对象当前是否可交互：全局压制优先，模态窗自身豁免（旧 UIAccess 口径）。
        /// </summary>
        /// <param name="uiObject">目标 UI 对象。</param>
        /// <param name="ignoreModal">忽略模态遮挡判定。</param>
        /// <returns>可交互为真。</returns>
        bool IsUIObjectInteractable(UnityEngine.GameObject uiObject, bool ignoreModal = false);

        /// <summary>
        /// 指定对象是否被模态遮挡；模态窗自身视图不受自己压制。
        /// </summary>
        /// <param name="uiObject">目标 UI 对象。</param>
        /// <returns>被遮挡为真。</returns>
        bool IsBlockedByModal(UnityEngine.GameObject uiObject);

        /// <summary>
        /// 按窗口标识异步关闭；未命中为空操作（旧 UIAccess.Close 口径）。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        void Close(string windowId);

        /// <summary>是否存在模态窗遮挡交互（全局压制位或模态在栈；旧 UIAccess 口径）。</summary>
        bool IsInteractionBlockedByModal { get; }

        /// <summary>
        /// 关闭全部窗口（含停放；逐窗异步，不等待终止）。
        /// </summary>
        void CloseAll();

        /// <summary>获取 UI 诊断快照。</summary>
        UIDiagnostics Diagnostics { get; }

        /// <summary>
        /// 捕获 UI 诊断快照（只读；调试与自动化使用）。
        /// </summary>
        /// <returns>窗口/导航/Loading/Toast 与计数的快照。</returns>
        UISnapshot CaptureSnapshot();

        /// <summary>
        /// 清空停放缓存（常驻窗口豁免；与低内存/主场景切换同一路径）。
        /// </summary>
        void TrimCache();

        /// <summary>获取对话框服务；展示器未注入时 ShowAsync 返回 Unsupported。</summary>
        IUIDialogService Dialogs { get; }

        /// <summary>获取 Toast 服务；展示器未注入时为空操作。</summary>
        IUIToastService Toast { get; }

        /// <summary>获取 Loading 服务；展示器未注入时为空操作。</summary>
        IUILoadingService Loading { get; }
    }
}
