using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Dialogs;
using Moirai.Atropos.UI.Loading;
using Moirai.Atropos.UI.Toast;
using UnityEngine;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.UI
{
    /// <summary>
    /// UI 服务静态门面：业务代码的唯一 UI 入口；后端经 <see cref="UIServiceSettings"/> 选择，默认实现 <see cref="Runtime.DefaultUIBackend"/>。
    /// </summary>
    /// <remarks>
    /// 与其余内置服务门面同形态：<c>[ProviderHandlerHost]</c> 生成 <c>Handler</c> / <c>IsValid</c> / <c>WarmHandler</c> / 测试接缝， <br />
    /// 懒装配经 <see cref="UIBackendAssembly"/> 解析（已登记契约优先 → 否则按设置构建），由生成宿主完成注册。 <br />
    /// 读面与关窗类经 <c>Internal_PeekHandler()?.</c> 静默降级：未就绪时返回安全默认值或空操作； <br />
    /// 开窗与系统返回走 <c>RequireHandler()</c>：窗口是显式请求，未装配即判红而非静默丢弃。
    /// </remarks>
    [ProviderHandlerHost(typeof(IUIService))]
    public static partial class UIService
    {
        #region 装配 [ASSEMBLY]

        /// <summary>
        /// 懒链 settings 来源：复用已登记的 UI 服务实例，否则按设置构建。
        /// </summary>
        /// <returns>待注册的 UI 服务实例；不为 <c>null</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static IUIService GetHandlerFromSettings() => UIBackendAssembly.Resolve();

        #endregion

        #region 查询 [QUERIES]

        /// <summary>取当前最上层模态窗口；无模态或未就绪为 <c>null</c>。</summary>
        public static UIWindow CurrentModal => Internal_PeekHandler()?.CurrentModal;

        /// <summary>取首个 UGUI 后端宿主的 UI 相机；无 UGUI 后端、宿主未初始化或未就绪为 <c>null</c>。</summary>
        public static Camera UICamera => Internal_PeekHandler()?.UICamera;

        /// <summary>是否存在模态窗遮挡交互；未就绪为 <c>false</c>。</summary>
        public static bool IsInteractionBlockedByModal => Internal_PeekHandler()?.IsInteractionBlockedByModal ?? false;

        /// <summary>获取 UI 诊断；未就绪为 <c>null</c>。</summary>
        public static UIDiagnostics Diagnostics => Internal_PeekHandler()?.Diagnostics;

        /// <summary>获取对话框服务；未就绪为 <c>null</c>。</summary>
        public static IUIDialogService Dialogs => Internal_PeekHandler()?.Dialogs;

        /// <summary>获取 Toast 服务；未就绪为 <c>null</c>。</summary>
        public static IUIToastService Toast => Internal_PeekHandler()?.Toast;

        /// <summary>获取 Loading 服务；未就绪为 <c>null</c>。</summary>
        public static IUILoadingService Loading => Internal_PeekHandler()?.Loading;

        /// <summary>
        /// 按窗口标识取栈内窗口。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <returns>命中的窗口；未命中或未就绪为 <c>null</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UIWindow GetWindow(string windowId) => Internal_PeekHandler()?.GetWindow(windowId);

        /// <summary>
        /// 查询窗口是否在栈内。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <returns>在栈内为真；未就绪为 <c>false</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool HasWindow(string windowId) => Internal_PeekHandler()?.HasWindow(windowId) ?? false;

        /// <summary>
        /// 取栈顶窗口。
        /// </summary>
        /// <returns>栈顶窗口；空栈或未就绪为 <c>null</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UIWindow GetTopWindow() => Internal_PeekHandler()?.GetTopWindow();

        /// <summary>
        /// 指定 UI 对象当前是否可交互：全局压制优先，模态窗自身豁免。
        /// </summary>
        /// <param name="uiObject">目标 UI 对象。</param>
        /// <param name="ignoreModal">忽略模态遮挡判定。</param>
        /// <returns>可交互为真；未就绪为 <c>false</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsUIObjectInteractable(GameObject uiObject, bool ignoreModal = false) =>
            Internal_PeekHandler()?.IsUIObjectInteractable(uiObject, ignoreModal) ?? false;

        /// <summary>
        /// 指定对象是否被模态遮挡；模态窗自身视图不受自己压制。
        /// </summary>
        /// <param name="uiObject">目标 UI 对象。</param>
        /// <returns>被遮挡为真；未就绪为 <c>false</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsBlockedByModal(GameObject uiObject) =>
            Internal_PeekHandler()?.IsBlockedByModal(uiObject) ?? false;

        /// <summary>
        /// 捕获 UI 诊断快照（只读；调试与自动化使用）。
        /// </summary>
        /// <returns>窗口/导航/Loading/Toast 与计数的快照；未就绪为 <c>null</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UISnapshot CaptureSnapshot() => Internal_PeekHandler()?.CaptureSnapshot();

        #endregion

        #region 开窗 [OPEN]

        /// <summary>
        /// 异步开窗：按类型化窗口与参数打开。
        /// </summary>
        /// <typeparam name="TWindow">窗口类型。</typeparam>
        /// <typeparam name="TArgs">参数类型。</typeparam>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="args">开窗参数。</param>
        /// <param name="options">开窗选项。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果；服务未装配时以 <see cref="EUIErrorCode.BackendUnavailable"/> 收尾，不抛异常。</returns>
        public static UniTask<UIOpenResult> OpenAsync<TWindow, TArgs>(string windowId, TArgs args,
            UIOpenOptions options = default, CancellationToken ct = default) where TWindow : UIWindow, new()
        {
            IUIService handler = Internal_PeekHandler();
            return handler != null
                ? handler.OpenAsync<TWindow, TArgs>(windowId, args, options, ct)
                : UniTask.FromResult(new UIOpenResult(EUIErrorCode.BackendUnavailable, null));
        }

        /// <summary>
        /// 异步开窗：按强类型请求打开动态路由。
        /// </summary>
        /// <typeparam name="TArgs">开窗参数类型。</typeparam>
        /// <param name="request">开窗请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>开窗结果；服务未装配时以 <see cref="EUIErrorCode.BackendUnavailable"/> 收尾，不抛异常。</returns>
        public static UniTask<UIOpenResult> OpenAsync<TArgs>(UIOpenRequest<TArgs> request, CancellationToken ct = default)
            where TArgs : IUIParameterSet
        {
            IUIService handler = Internal_PeekHandler();
            return handler != null
                ? handler.OpenAsync(request, ct)
                : UniTask.FromResult(new UIOpenResult(EUIErrorCode.BackendUnavailable, null));
        }

        #endregion

        #region 关窗与系统返回 [CLOSE & SYSTEM BACK]

        /// <summary>
        /// 异步关窗；未就绪为空操作。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="options">关窗选项。</param>
        /// <param name="ct">取消令牌。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static UniTask CloseAsync(UIWindowHandle handle, UICloseOptions options = default,
            CancellationToken ct = default) =>
            Internal_PeekHandler()?.CloseAsync(handle, options, ct) ?? UniTask.CompletedTask;

        /// <summary>
        /// 按窗口标识异步关闭；未命中或未就绪为空操作。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Close(string windowId) => Internal_PeekHandler()?.Close(windowId);

        /// <summary>关闭全部窗口（含停放；逐窗异步，不等待终止）；未就绪为空操作。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void CloseAll() => Internal_PeekHandler()?.CloseAll();

        /// <summary>
        /// 处理系统返回：优先关闭非路由模态窗，其次回退页面。
        /// </summary>
        /// <returns>已处理为真；未就绪为 <c>false</c>。</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool HandleSystemBack() => Internal_PeekHandler()?.HandleSystemBack() ?? false;

        /// <summary>清空停放缓存（常驻窗口豁免）；未就绪为空操作。</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void TrimCache() => Internal_PeekHandler()?.TrimCache();

        #endregion
    }
}
