using System;
using System.Threading;
using Moirai.Atropos.UI.Core;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 窗口基类：提供身份、注册元数据、后端视图槽位、上下文与全量生命周期虚钩子。
    /// </summary>
    /// <remarks>
    /// Core 仍只经 <see cref="IUIWindowLifecycle"/>/<c>IUIWindowActivation</c> 接口派发， <br />
    /// 本类显式实现并转到 <c>protected virtual</c> 空钩子：业务窗口只覆写需要的钩子， <br />
    /// 每窗 3–5 个空方法消失；调用顺序唯一，不存在接口/虚方法两套。
    /// </remarks>
    public abstract class UIWindow : IUIWindowLifecycle, IUIWindowActivation
    {
        /// <summary>获取窗口句柄。</summary>
        public UIWindowHandle Handle { get; private set; }

        /// <summary>获取窗口标识。</summary>
        public string WindowId { get; private set; }

        /// <summary>获取窗口层级。</summary>
        public int WindowLayer { get; private set; }

        /// <summary>获取窗口视图资产位置。</summary>
        public string AssetLocation { get; private set; }

        /// <summary>获取窗口是否从内置资源装载。</summary>
        public bool FromResources { get; private set; }

        /// <summary>获取窗口是否为全屏窗口。</summary>
        public bool FullScreen { get; private set; }

        /// <summary>获取窗口是否为模态窗口。</summary>
        public bool IsModal { get; private set; }

        /// <summary>
        /// 设置窗口模态档；由注册/开窗协调器按描述符与层级解析后写入。
        /// </summary>
        /// <param name="isModal">是否模态。</param>
        internal void SetModal(bool isModal)
        {
            IsModal = isModal;
        }

        /// <summary>获取窗口当前装载的后端视图；未装载时为 <c>null</c>。</summary>
        public IUIView View { get; private set; }

        /// <summary>获取窗口当前绑定作用域；未绑定时为 <c>null</c>。</summary>
        public IBindingScope BindingScope { get; private set; }

        /// <summary>获取窗口运行期状态；引用语义，生命周期原位迁移。</summary>
        public UIWindowRuntimeState Runtime { get; } = new UIWindowRuntimeState();

        /// <summary>获取过渡代次守卫：开窗/关窗续体按值捕获轮次，被接管时旧续体自动失配。</summary>
        public UIWindowEpochGuard EpochGuard { get; } = new UIWindowEpochGuard(null);

        /// <summary>获取窗口必需的后端能力矩阵；默认无必需能力，窗口类可覆写声明。</summary>
        public virtual EUIBackendCapability RequiredCapabilities => EUIBackendCapability.None;

        /// <summary>获取是否为常驻窗口：TrimCache（主场景切换/低内存）豁免销毁；默认 false，常驻 HUD 类窗口覆写声明。</summary>
        /// <remarks>
        /// 停放 TTL 到期销毁不受本标记影响；预设定档（HUD）接入后由描述符承载并经源生成发射。
        /// </remarks>
        public virtual bool IsPersistent => false;

        /// <summary>获取窗口上下文（Core 开窗时注入）；未开窗为 <c>null</c>。</summary>
        public UIWindowContext Context { get; internal set; }

        /// <summary>窗口栈条目（随窗口复用；停放重开不重复分配）。</summary>
        internal UIWindowEntry LedgerEntry { get; set; }

        /// <summary>窗口寿命令牌源；首次取用时创建，最终销毁时取消（停放不取消）。</summary>
        private CancellationTokenSource _lifetimeCancellation;

        /// <summary>获取窗口寿命令牌：只在最终销毁时取消，停放与重开不取消。</summary>
        internal CancellationToken LifetimeToken
        {
            get
            {
                _lifetimeCancellation ??= new CancellationTokenSource();
                return _lifetimeCancellation.Token;
            }
        }

        /// <summary>
        /// 取消窗口寿命令牌；由 Core 在最终销毁路径调用，幂等。
        /// </summary>
        internal void CancelLifetime()
        {
            _lifetimeCancellation?.Cancel();
        }

        /// <summary>
        /// 设置或清除窗口的后端视图句柄；由 Core 生命周期管理。
        /// </summary>
        /// <param name="view">后端视图；传空清除。</param>
        internal void SetView(IUIView view)
        {
            View = view;
        }

        /// <summary>
        /// 绑定窗口作用域；已有作用域时拒绝覆盖。
        /// </summary>
        /// <param name="scope">绑定作用域。</param>
        internal void SetBindingScope(IBindingScope scope)
        {
            if (BindingScope != null)
            {
                throw new InvalidOperationException("UIWINDOW: 窗口已存在绑定作用域。");
            }

            BindingScope = scope ?? throw new ArgumentNullException(nameof(scope));
        }

        /// <summary>
        /// 释放并清空窗口绑定作用域；幂等。
        /// </summary>
        internal void ReleaseBindingScope()
        {
            var scope = BindingScope;
            BindingScope = null;
            scope?.Dispose();
        }

        /// <summary>
        /// 初始化窗口身份与注册元数据；由 Core 调用，业务不自行赋值。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="windowLayer">窗口层级。</param>
        /// <param name="assetLocation">窗口视图资产位置。</param>
        /// <param name="fromResources">是否从内置资源装载。</param>
        /// <param name="fullScreen">是否为全屏窗口。</param>
        internal void Initialize(UIWindowHandle handle, string windowId, int windowLayer,
            string assetLocation, bool fromResources, bool fullScreen)
        {
            Handle = handle;
            WindowId = windowId;
            WindowLayer = windowLayer;
            AssetLocation = assetLocation;
            FromResources = fromResources;
            FullScreen = fullScreen;
        }

        /// <summary>
        /// 附着窗口上下文；Core 开窗时调用，窗口实例一生仅一次。
        /// </summary>
        /// <param name="context">窗口上下文。</param>
        internal void AttachContext(UIWindowContext context)
        {
            if (Context != null)
            {
                return;
            }

            Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        // ── IUIWindowLifecycle 显式实现 → protected virtual（Core 经接口派发，顺序唯一） ──

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUIWindowLifecycle.OnViewReady(IUIView view) => OnViewReady(view);

        /// <summary>
        /// 后端视图装载完成、绑定作用域创建前调用。
        /// </summary>
        protected virtual void OnViewReady(IUIView view)
        {
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUIWindowLifecycle.OnDataFill() => OnDataFill();

        /// <summary>
        /// 静态数据填充：绑定作用域建立后、开窗过渡前调用；首次装载与停放复用均触发。
        /// </summary>
        /// <remarks>
        /// 与响应式绑定的 BindView 同批次派发，但不要求窗口实现 IUIWindowBinding；
        /// 非绑定窗口在此统一做数据读取与填充，避免在 OnViewReady/OnOpened 两处重复并靠标志位防重，
        /// 也避免为纯静态填充而创建空转的 BindingContext。
        /// </remarks>
        protected virtual void OnDataFill()
        {
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUIWindowLifecycle.OnOpened() => OnOpened();

        /// <summary>
        /// 窗口完成开启或停放复用后调用。
        /// </summary>
        protected virtual void OnOpened()
        {
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUIWindowLifecycle.OnClosing() => OnClosing();

        /// <summary>
        /// 窗口进入关闭流程时调用。
        /// </summary>
        protected virtual void OnClosing()
        {
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUIWindowLifecycle.OnParked() => OnParked();

        /// <summary>
        /// 窗口停放、绑定解绑后调用。
        /// </summary>
        protected virtual void OnParked()
        {
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUIWindowLifecycle.OnDestroyed() => OnDestroyed();

        /// <summary>
        /// 窗口视图与绑定释放后调用。
        /// </summary>
        protected virtual void OnDestroyed()
        {
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUIWindowLifecycle.OnOpenFailed() => OnOpenFailed();

        /// <summary>
        /// 开窗装载或绑定失败、资源回滚后调用。
        /// </summary>
        protected virtual void OnOpenFailed()
        {
        }

        // ── IUIWindowActivation 显式实现 → protected virtual（激活并入核心，V4.0-01） ──

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUIWindowActivation.OnActivated() => OnActivated();

        /// <summary>
        /// 窗口完成开启或停放复用后调用；窗口转发给自身 ViewModel 的 Activate。
        /// </summary>
        protected virtual void OnActivated()
        {
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUIWindowActivation.OnDeactivated() => OnDeactivated();

        /// <summary>
        /// 窗口停放（VM 保留）时调用；转发给 ViewModel 的 Deactivate。
        /// </summary>
        protected virtual void OnDeactivated()
        {
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void IUIWindowActivation.OnWindowDisposed() => OnWindowDisposed();

        /// <summary>
        /// 窗口销毁（VM 释放）时调用；转发给 ViewModel 的 Dispose。
        /// </summary>
        protected virtual void OnWindowDisposed()
        {
        }
    }
}
