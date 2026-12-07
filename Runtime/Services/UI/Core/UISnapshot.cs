using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 单窗口诊断快照（只读）：身份、生命周期态、显隐与交互、层级/深度、停放与导航归属。
    /// </summary>
    /// <remarks>快照字段只取运行期真实持有的数据；未落地的字段（如后端标识）不在此伪造。</remarks>
    public readonly struct UIWindowSnapshot
    {
        /// <summary>
        /// 构造窗口快照。
        /// </summary>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="handleId">句柄编号。</param>
        /// <param name="generation">实例代次。</param>
        /// <param name="state">生命周期状态。</param>
        /// <param name="visible">是否可见。</param>
        /// <param name="interactable">是否可交互。</param>
        /// <param name="depth">逻辑深度。</param>
        /// <param name="layer">窗口层级。</param>
        /// <param name="isModal">是否模态。</param>
        /// <param name="isPersistent">是否常驻（豁免清缓存）。</param>
        /// <param name="isParked">是否在停放表中。</param>
        /// <param name="cacheRemainingSeconds">停放剩余秒数；负值表示永久停放，非停放为 0。</param>
        /// <param name="inNavigation">是否属于导航页面历史。</param>
        /// <param name="hasBindingScope">是否存在绑定作用域。</param>
        /// <param name="assetLocation">视图资产地址。</param>
        /// <param name="fromResources">视图是否走内置资源档。</param>
        public UIWindowSnapshot(string windowId, int handleId, ushort generation, EUIWindowState state,
            bool visible, bool interactable, int depth, int layer, bool isModal, bool isPersistent, bool isParked,
            float cacheRemainingSeconds, bool inNavigation, bool hasBindingScope, string assetLocation,
            bool fromResources)
        {
            WindowId = windowId;
            HandleId = handleId;
            Generation = generation;
            State = state;
            Visible = visible;
            Interactable = interactable;
            Depth = depth;
            Layer = layer;
            IsModal = isModal;
            IsPersistent = isPersistent;
            IsParked = isParked;
            CacheRemainingSeconds = cacheRemainingSeconds;
            InNavigation = inNavigation;
            HasBindingScope = hasBindingScope;
            AssetLocation = assetLocation;
            FromResources = fromResources;
        }

        /// <summary>获取窗口标识。</summary>
        public string WindowId { get; }

        /// <summary>获取句柄编号。</summary>
        public int HandleId { get; }

        /// <summary>获取实例代次。</summary>
        public ushort Generation { get; }

        /// <summary>获取生命周期状态。</summary>
        public EUIWindowState State { get; }

        /// <summary>获取是否可见。</summary>
        public bool Visible { get; }

        /// <summary>获取是否可交互。</summary>
        public bool Interactable { get; }

        /// <summary>获取逻辑深度。</summary>
        public int Depth { get; }

        /// <summary>获取窗口层级。</summary>
        public int Layer { get; }

        /// <summary>获取是否模态。</summary>
        public bool IsModal { get; }

        /// <summary>获取是否常驻窗口（清缓存豁免）。</summary>
        public bool IsPersistent { get; }

        /// <summary>获取是否在停放表中。</summary>
        public bool IsParked { get; }

        /// <summary>获取停放剩余秒数；负值表示永久停放，非停放为 0。</summary>
        public float CacheRemainingSeconds { get; }

        /// <summary>获取是否属于导航页面历史。</summary>
        public bool InNavigation { get; }

        /// <summary>获取是否存在绑定作用域。</summary>
        public bool HasBindingScope { get; }

        /// <summary>获取视图资产地址。</summary>
        public string AssetLocation { get; }

        /// <summary>获取视图是否走内置资源档。</summary>
        public bool FromResources { get; }
    }

    /// <summary>
    /// 诊断计数快照（只读）：开/关/失败计数与最近错误。
    /// </summary>
    public readonly struct UIDiagnosticsSnapshot
    {
        /// <summary>
        /// 构造诊断计数快照。
        /// </summary>
        /// <param name="openWindowCount">累计开窗数。</param>
        /// <param name="closeWindowCount">累计关窗数。</param>
        /// <param name="openFailureCount">累计开窗失败数。</param>
        /// <param name="hookFailureCount">累计钩子失败数。</param>
        /// <param name="transitionTimeoutCount">累计转场超时数。</param>
        /// <param name="lastErrorCode">最近开窗失败错误码。</param>
        /// <param name="lastErrorWindowId">最近开窗失败窗口标识。</param>
        public UIDiagnosticsSnapshot(int openWindowCount, int closeWindowCount, int openFailureCount,
            int hookFailureCount, int transitionTimeoutCount, EUIErrorCode lastErrorCode, string lastErrorWindowId)
        {
            OpenWindowCount = openWindowCount;
            CloseWindowCount = closeWindowCount;
            OpenFailureCount = openFailureCount;
            HookFailureCount = hookFailureCount;
            TransitionTimeoutCount = transitionTimeoutCount;
            LastErrorCode = lastErrorCode;
            LastErrorWindowId = lastErrorWindowId;
        }

        /// <summary>获取累计开窗数。</summary>
        public int OpenWindowCount { get; }

        /// <summary>获取累计关窗数。</summary>
        public int CloseWindowCount { get; }

        /// <summary>获取累计开窗失败数。</summary>
        public int OpenFailureCount { get; }

        /// <summary>获取累计钩子失败数。</summary>
        public int HookFailureCount { get; }

        /// <summary>获取累计转场超时数。</summary>
        public int TransitionTimeoutCount { get; }

        /// <summary>获取最近开窗失败错误码。</summary>
        public EUIErrorCode LastErrorCode { get; }

        /// <summary>获取最近开窗失败窗口标识。</summary>
        public string LastErrorWindowId { get; }
    }

    /// <summary>
    /// UI 服务诊断快照：窗口（栈序 + 停放）、导航、模态/栈顶/焦点、Loading、Toast、计数与最近事件（§12.3）。
    /// </summary>
    public sealed class UISnapshot
    {
        /// <summary>
        /// 构造诊断快照。
        /// </summary>
        /// <param name="windows">窗口快照（栈序在前，停放在后）。</param>
        /// <param name="navigationDepth">导航历史深度。</param>
        /// <param name="currentPageId">当前页窗口标识。</param>
        /// <param name="modalWindowId">当前模态窗口标识。</param>
        /// <param name="topWindowId">栈顶窗口标识。</param>
        /// <param name="focusWindowId">焦点所属窗口句柄编号；无焦点为 0。</param>
        /// <param name="loadingActiveCount">Loading 引用计数。</param>
        /// <param name="loadingShowing">Loading 是否在屏。</param>
        /// <param name="toastActiveCount">Toast 在屏数量。</param>
        /// <param name="diagnostics">计数与最近错误。</param>
        /// <param name="events">最近事件（新事件在前）。</param>
        public UISnapshot(UIWindowSnapshot[] windows, int navigationDepth, string currentPageId,
            string modalWindowId, string topWindowId, int focusWindowId, int loadingActiveCount, bool loadingShowing,
            int toastActiveCount, UIDiagnosticsSnapshot diagnostics, UIDiagnosticEvent[] events)
        {
            Windows = windows ?? System.Array.Empty<UIWindowSnapshot>();
            NavigationDepth = navigationDepth;
            CurrentPageId = currentPageId;
            ModalWindowId = modalWindowId;
            TopWindowId = topWindowId;
            FocusWindowId = focusWindowId;
            LoadingActiveCount = loadingActiveCount;
            LoadingShowing = loadingShowing;
            ToastActiveCount = toastActiveCount;
            Diagnostics = diagnostics;
            Events = events ?? System.Array.Empty<UIDiagnosticEvent>();
        }

        /// <summary>获取窗口快照（栈序在前，停放在后）。</summary>
        public UIWindowSnapshot[] Windows { get; }

        /// <summary>获取导航历史深度。</summary>
        public int NavigationDepth { get; }

        /// <summary>获取当前页窗口标识；无页面为 <c>null</c>。</summary>
        public string CurrentPageId { get; }

        /// <summary>获取当前模态窗口标识；无模态为 <c>null</c>。</summary>
        public string ModalWindowId { get; }

        /// <summary>获取栈顶窗口标识；空栈为 <c>null</c>。</summary>
        public string TopWindowId { get; }

        /// <summary>获取焦点所属窗口句柄编号；无焦点为 0。</summary>
        public int FocusWindowId { get; }

        /// <summary>获取 Loading 引用计数。</summary>
        public int LoadingActiveCount { get; }

        /// <summary>获取 Loading 是否在屏。</summary>
        public bool LoadingShowing { get; }

        /// <summary>获取 Toast 在屏数量。</summary>
        public int ToastActiveCount { get; }

        /// <summary>获取计数与最近错误。</summary>
        public UIDiagnosticsSnapshot Diagnostics { get; }

        /// <summary>获取最近事件（新事件在前）。</summary>
        public UIDiagnosticEvent[] Events { get; }
    }
}
