using System;

namespace Moirai.Atropos.UI.Contracts
{
    /// <summary>
    /// 提供窗口的身份、注册元数据与后端视图槽位。
    /// </summary>
    public abstract class UIWindow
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
        public void SetModal(bool isModal)
        {
            IsModal = isModal;
        }

        /// <summary>获取窗口当前装载的后端视图；未装载时为 <c>null</c>。</summary>
        public IUIView View { get; private set; }

        /// <summary>获取窗口当前绑定作用域；未绑定时为 <c>null</c>。</summary>
        public IBindingScope BindingScope { get; private set; }

        /// <summary>获取窗口运行期状态；引用语义，生命周期原位迁移。</summary>
        public UIWindowRuntimeState Runtime { get; } = new UIWindowRuntimeState();

        /// <summary>
        /// 获取过渡代次守卫：开窗/关窗续体按值捕获轮次，被接管时旧续体自动失配。
        /// </summary>
        public UIWindowEpochGuard EpochGuard { get; } = new UIWindowEpochGuard(null);

        /// <summary>获取窗口必需的后端能力矩阵；默认无必需能力，窗口类可覆写声明。</summary>
        public virtual EUIBackendCapability RequiredCapabilities => EUIBackendCapability.None;

        /// <summary>
        /// 获取是否为常驻窗口：TrimCache（主场景切换/低内存）豁免销毁；默认 false，常驻 HUD 类窗口覆写声明。
        /// </summary>
        /// <remarks>
        /// 停放 TTL 到期销毁不受本标记影响；预设定档（HUD）接入后由描述符承载并经源生成发射。
        /// </remarks>
        public virtual bool IsPersistent => false;

        /// <summary>
        /// 设置或清除窗口的后端视图句柄；由 Core 生命周期管理。
        /// </summary>
        /// <param name="view">后端视图；传空清除。</param>
        public void SetView(IUIView view)
        {
            View = view;
        }

        /// <summary>绑定窗口作用域；已有作用域时拒绝覆盖。</summary>
        public void SetBindingScope(IBindingScope scope)
        {
            if (BindingScope != null)
            {
                throw new InvalidOperationException("UIWINDOW: 窗口已存在绑定作用域。");
            }

            BindingScope = scope ?? throw new ArgumentNullException(nameof(scope));
        }

        /// <summary>释放并清空窗口绑定作用域；幂等。</summary>
        public void ReleaseBindingScope()
        {
            var scope = BindingScope;
            BindingScope = null;
            scope?.Dispose();
        }

        /// <summary>
        /// 初始化窗口身份与注册元数据。
        /// </summary>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="windowId">窗口标识。</param>
        /// <param name="windowLayer">窗口层级。</param>
        /// <param name="assetLocation">窗口视图资产位置。</param>
        /// <param name="fromResources">是否从内置资源装载。</param>
        /// <param name="fullScreen">是否为全屏窗口。</param>
        public void Initialize(UIWindowHandle handle, string windowId, int windowLayer,
            string assetLocation, bool fromResources, bool fullScreen)
        {
            Handle = handle;
            WindowId = windowId;
            WindowLayer = windowLayer;
            AssetLocation = assetLocation;
            FromResources = fromResources;
            FullScreen = fullScreen;
        }
    }
}
