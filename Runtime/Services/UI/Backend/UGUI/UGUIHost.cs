using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Asset;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.UGUI
{
    /// <summary>
    /// UGUI 独立窗口宿主：按 HostMode 认领 UI 根下的画布，或自建 Canvas、GraphicRaycaster、Camera 与安全区节点。
    /// </summary>
    /// <remarks>
    /// UI 根经 <see cref="UIRootBinding"/> 三档解析（绑定 → 同名场景根 → 兜底新建），宿主不持有任何按名连线。
    /// 视图根挂在安全区节点下；深度由各视图自持 Canvas 的 sortingOrder 承载。
    /// </remarks>
    public sealed class UGUIHost : IUIHost, IUIWidgetHost
    {
        /// <summary>后端描述符。</summary>
        private readonly UGUIBackendDescriptor _descriptor;

        /// <summary>宿主 Canvas。</summary>
        private Canvas _canvasRoot;

        /// <summary>UI 相机。</summary>
        /// <summary>UI 相机；OwnRoot 或 Auto 自建画布时为本宿主创建，认领场景根时为场景画布相机。</summary>
        private Camera _uiCamera;

        /// <summary>UI 相机是否归本宿主所有；认领场景画布时为假，关停不得销毁。</summary>
        private bool _ownsCamera;

        /// <summary>所有 UI 对象统一使用的层。</summary>
        private int _uiLayer = 5;

        /// <summary>获取或设置所有 UI 对象统一使用的层；须被 UI 相机 culling mask 包含。</summary>
        public int UILayer
        {
            get => _uiLayer;
            set
            {
                _uiLayer = value < 0 ? 0 : value > 31 ? 31 : value;
                if (_canvasRoot != null)
                {
                    _canvasRoot.gameObject.layer = _uiLayer;
                }

                if (_safeAreaRoot != null)
                {
                    _safeAreaRoot.gameObject.layer = _uiLayer;
                }

                if (_uiCamera != null && _ownsCamera)
                {
                    _uiCamera.cullingMask |= 1 << _uiLayer;
                }
            }
        }

        /// <summary>安全区节点。</summary>
        private RectTransform _safeAreaRoot;

        /// <summary>视图资产装载器；生产默认走 AssetService/Resources。</summary>
        private readonly Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> _viewLoader;

        /// <summary>认领的 EventSystem（归 UI 根/场景所有，关停时不得销毁）。</summary>
        private EventSystem _existingEventSystem;

        /// <summary>Canvas 根是否为本宿主自建（认领 UICanvas 时为 false，关停时不得销毁）。</summary>
        private bool _ownsCanvasRoot;

        /// <summary>UI 相机裁剪掩码；生产装配可传专用 UI 层，默认全层。</summary>
        private readonly int _uiCullingMask;

        /// <summary>UI 相机清屏方式；默认 SolidColor。</summary>
        private readonly CameraClearFlags _uiClearFlags;

        /// <summary>UI 相机深度；默认 0。</summary>
        private readonly float _uiCameraDepth;

        /// <summary>本宿主创建的全部视图（供诊断快照与关停清理）。</summary>
        private readonly List<UGUIView> _views = new List<UGUIView>(16);

        /// <summary>本宿主创建的全部子视图（供诊断快照与关停清理）。</summary>
        private readonly List<UGUIWidgetView> _widgets = new List<UGUIWidgetView>(8);

        /// <summary>
        /// 构造 UGUI 宿主。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        public UGUIHost(UGUIBackendDescriptor descriptor)
            : this(descriptor, null, -1, CameraClearFlags.SolidColor)
        {
        }

        /// <summary>
        /// 构造 UGUI 宿主，可注入视图装载器用于隔离测试或宿主定制。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        /// <param name="viewLoader">视图资产装载器；空值使用生产装载器。</param>
        public UGUIHost(UGUIBackendDescriptor descriptor,
            Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> viewLoader)
            : this(descriptor, viewLoader, -1, CameraClearFlags.SolidColor)
        {
        }

        /// <summary>
        /// 构造 UGUI 宿主，可指定 UI 相机裁剪掩码与清屏方式。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        /// <param name="viewLoader">视图资产装载器；空值使用生产装载器。</param>
        /// <param name="uiCullingMask">UI 相机裁剪掩码。</param>
        /// <param name="uiClearFlags">UI 相机清屏方式。</param>
        /// <param name="uiCameraDepth">UI 相机深度；须高于场景相机，与场景相机并列时渲染次序才确定。</param>
        public UGUIHost(UGUIBackendDescriptor descriptor,
            Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> viewLoader,
            int uiCullingMask, CameraClearFlags uiClearFlags, float uiCameraDepth = 0f)
        {
            _descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
            _viewLoader = viewLoader ?? LoadViewAssetAsync;
            _uiCullingMask = uiCullingMask;
            _uiClearFlags = uiClearFlags;
            _uiCameraDepth = uiCameraDepth;
        }

        /// <summary>获取宿主 Canvas；未初始化为 <c>null</c>。</summary>
        public Canvas CanvasRoot => _canvasRoot;

        /// <summary>获取 UI 相机；未初始化为 <c>null</c>。</summary>
        public Camera UICamera => _uiCamera;

        /// <summary>获取安全区节点；未初始化为 <c>null</c>。</summary>
        public RectTransform SafeAreaRoot => _safeAreaRoot;

        /// <summary>
        /// 初始化宿主：创建 UI 相机、Canvas 根（含 Raycaster 与缩放器）与安全区节点；幂等。
        /// </summary>
        /// <remarks>
        /// <see cref="EUIHostMode.OwnRoot"/> 自建相机与画布；<see cref="EUIHostMode.Auto"/>/<see cref="EUIHostMode.SharedRoot"/>/
        /// <see cref="EUIHostMode.Overlay"/> 认领 <see cref="UIRootBinding"/> 解析出的 UI 根下的画布（继承其统一预设置，如 3D 效果、缩放与拾取配置）。
        /// Auto/SharedRoot/Overlay 在 UI 根尚未就绪时不建画布，留待 <see cref="CreateView"/> 惰性认领；
        /// 本阶段只查不建——Auto 兜底新建停在 <see cref="EnsureCanvasReady"/>，免得空场景里的 Initialize 就凭空立起一个根。
        /// </remarks>
        /// <returns>初始化结果。</returns>
        public UIHostInitializeResult Initialize()
        {
            if (_canvasRoot != null)
            {
                return new UIHostInitializeResult(EUIErrorCode.None);
            }

            if (_descriptor.HostMode == EUIHostMode.OwnRoot)
            {
                BuildOwnedCanvas();
            }
            else
            {
                TryAdoptSharedCanvas(false);
            }

            EnsureEventSystem();
            ApplyCurrentSafeArea();

            return new UIHostInitializeResult(EUIErrorCode.None);
        }

        /// <summary>
        /// 确保画布根就绪：OwnRoot 自建；Auto 认领 UI 根下的画布并在根缺席时兜底建根；SharedRoot/Overlay 只认领不建根。
        /// </summary>
        private void EnsureCanvasReady()
        {
            if (_safeAreaRoot != null)
            {
                return;
            }

            if (_descriptor.HostMode == EUIHostMode.OwnRoot)
            {
                BuildOwnedCanvas();
            }
            else if (!TryAdoptSharedCanvas(_descriptor.HostMode == EUIHostMode.Auto))
            {
                // UI 根下没有画布（测试/独立应用）：画布自建，Auto 已先把根立起来承载它。
                BuildOwnedCanvas();
            }

            EnsureEventSystem();
            ApplyCurrentSafeArea();
        }

        /// <summary>
        /// 自建相机与画布根（OwnRoot 为 ScreenSpaceCamera 且留在场景顶层，其余模式为 ScreenSpaceOverlay 并挂到 UI 根下）。
        /// </summary>
        private void BuildOwnedCanvas()
        {
            var isOwnRoot = _descriptor.HostMode == EUIHostMode.OwnRoot
                || _descriptor.HostMode == EUIHostMode.Auto;
            if (isOwnRoot)
            {
                var cameraObject = new GameObject("UICamera");
                _uiCamera = cameraObject.AddComponent<Camera>();
                _uiCamera.orthographic = true;
                _uiCamera.clearFlags = _uiClearFlags;
                _uiCamera.cullingMask = _uiCullingMask;
                _uiCamera.depth = _uiCameraDepth;
                _uiCamera.cullingMask |= 1 << _uiLayer;
                _ownsCamera = true;
            }

            var canvasObject = new GameObject("UGUIHost" + (isOwnRoot ? "" : "(" + _descriptor.Id + ")"));
            canvasObject.layer = _uiLayer;
            _canvasRoot = canvasObject.AddComponent<Canvas>();
            _canvasRoot.renderMode = isOwnRoot ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            _canvasRoot.worldCamera = _uiCamera;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();
            _ownsCanvasRoot = true;

            // 挂父级要在 Canvas 就位之后：Canvas 要求 RectTransform，先挂会把普通 Transform 塞进 UI 链。
            var canvasParent = ResolveOwnedCanvasParent();
            if (canvasParent != null)
            {
                _canvasRoot.transform.SetParent(canvasParent, false);
            }

            EnsureSafeAreaUnder(_canvasRoot.transform);
        }

        /// <summary>
        /// 取自建画布的父级：OwnRoot 留场景顶层，其余模式挂到已解析的 UI 根下统一编组。
        /// </summary>
        /// <returns>父级变换；无 UI 根或 OwnRoot 模式为 <c>null</c>。</returns>
        private Transform ResolveOwnedCanvasParent()
        {
            return _descriptor.HostMode == EUIHostMode.OwnRoot ? null : UIRootBinding.TryResolve();
        }

        /// <summary>
        /// 认领 UI 根下的画布作为宿主画布根。
        /// </summary>
        /// <remarks>
        /// 认领制——宿主不自建画布，画布由 <see cref="UIRootBinding"/> 解析出的 UI 根**向下找**得到，
        /// 窗口挂在其下以继承统一预设置（缩放器、拾取、3D 效果等）；安全区节点由宿主在认领画布下自建。
        /// UI 根上没有可认领的画布时返回 false（Auto 可稍后重试，仍取不到由调用方兜底自建）。
        /// </remarks>
        /// <param name="createRootIfMissing">UI 根三档全空时是否新建兜底根（仅 Auto 传真）。</param>
        /// <returns>是否认领成功。</returns>
        private bool TryAdoptSharedCanvas(bool createRootIfMissing)
        {
            var root = createRootIfMissing ? UIRootBinding.ResolveOrCreate() : UIRootBinding.TryResolve();
            var adopted = root != null ? root.GetComponentInChildren<Canvas>(true) : null;
            if (adopted == null)
            {
                return false;
            }

            _canvasRoot = adopted;
            _ownsCanvasRoot = false;
            adopted.gameObject.layer = _uiLayer;
            _uiCamera = adopted.worldCamera;
            _ownsCamera = false;
            EnsureSafeAreaUnder(adopted.transform);
            return true;
        }

        /// <summary>
        /// 把视图根及其全部子物体统一到指定层。
        /// </summary>
        /// <param name="transform">视图根。</param>
        /// <param name="layer">目标层。</param>
        private static void ApplyLayerRecursively(Transform transform, int layer)
        {
            transform.gameObject.layer = layer;
            for (var i = 0; i < transform.childCount; i++)
            {
                ApplyLayerRecursively(transform.GetChild(i), layer);
            }
        }

        /// <summary>
        /// 在指定父级下创建（或复用）宿主安全区节点。
        /// </summary>
        private void EnsureSafeAreaUnder(Transform parent)
        {            if (_safeAreaRoot != null)
            {
                return;
            }

            var safeAreaObject = new GameObject("SafeArea", typeof(RectTransform));
            safeAreaObject.layer = _uiLayer;
            _safeAreaRoot = (RectTransform)safeAreaObject.transform;
            _safeAreaRoot.SetParent(parent, false);
            _safeAreaRoot.anchorMin = Vector2.zero;
            _safeAreaRoot.anchorMax = Vector2.one;
            _safeAreaRoot.offsetMin = Vector2.zero;
            _safeAreaRoot.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// 认领场景既有 EventSystem：优先取 <see cref="UIRootBinding"/> 解析出的 UI 根下的实例，其次场景全局既有实例。
        /// </summary>
        /// <remarks>
        /// 认领制——宿主绝不自建 EventSystem（UI 根子级自带 EventSystem，由宿主侧经 UIRootBinding 登记）。
        /// 时序：宿主 Initialize 早于 UI 根就绪时此处取不到，留待 <see cref="CreateView"/> 惰性重试；
        /// EventSystem 是全局单例，晚认领不影响既有画布的事件投递。
        /// 键盘/手柄导航由 Core 的 <see cref="UIInputCoordinator"/> 统一裁决（要求顶层焦点目标 + 可交互态），
        /// 两条通道不会重复触发：InputModule 只在有 EventSystem 选中对象时投递 Submit/Navigate，
        /// 而本框架不预设选中对象。
        /// </remarks>
        private void EnsureEventSystem()
        {
            if (_existingEventSystem != null)
            {
                return;
            }

            _existingEventSystem = UIRootBinding.FindInRoot<EventSystem>();
            if (_existingEventSystem != null)
            {
                return;
            }

            _existingEventSystem = UObject.FindAnyObjectByType<EventSystem>();
        }

        /// <summary>
        /// 按当前屏幕安全区刷新宿主偏移；分辨率变化或窗口尺寸变化时可重复调用。
        /// </summary>
        public void ApplyCurrentSafeArea()
        {
            if (_safeAreaRoot == null)
            {
                return;
            }

            var safe = Screen.safeArea;
            var width = Screen.width;
            var height = Screen.height;
            if (width <= 0 || height <= 0)
            {
                return;
            }

            // 屏幕像素坐标换算为参考分辨率下的边距（CanvasScaler 1920×1080，match 0.5）。
            var scale = Mathf.Max(1f, Mathf.Min(width / 1920f, height / 1080f));
            ApplySafeArea(safe.xMin / scale, (height - safe.yMax) / scale,
                (width - safe.xMax) / scale, safe.yMin / scale);
        }

        /// <summary>
        /// 创建一个视图：根节点挂在安全区下，自持 Canvas（overrideSorting）、Raycaster 与 CanvasGroup。
        /// </summary>
        /// <param name="request">视图装载请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>装载完成的视图。</returns>
        public async UniTask<UGUIView> CreateView(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            EnsureCanvasReady();

            // UI 根可能晚于宿主初始化才就绪：每次建视图前惰性重认领 EventSystem（幂等）。
            EnsureEventSystem();

            var viewObject = await _viewLoader(request, ct);
            if (viewObject == null)
            {
                throw new UIException(EUIErrorCode.ViewAssetMissing,
                    $"UIHOST: 视图资产缺失 '{request.AssetLocation}'。");
            }

            if (!(viewObject.transform is RectTransform rect))
            {
                DestroyObject(viewObject);
                throw new UIException(EUIErrorCode.LoadFailed,
                    $"UIHOST: 视图资产根节点不是 RectTransform '{request.AssetLocation}'。");
            }

            viewObject.name = request.WindowId;
            ApplyLayerRecursively(viewObject.transform, _uiLayer);
            rect.SetParent(_safeAreaRoot, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            // UnityEngine.Object 的假空语义不适用于 ??，缺失组件必须显式判空后添加。
            var viewCanvas = viewObject.GetComponent<Canvas>();
            if (viewCanvas == null)
            {
                viewCanvas = viewObject.AddComponent<Canvas>();
            }

            var raycaster = viewObject.GetComponent<GraphicRaycaster>();
            if (raycaster == null)
            {
                raycaster = viewObject.AddComponent<GraphicRaycaster>();
            }

            var group = viewObject.GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = viewObject.AddComponent<CanvasGroup>();
            }

            viewCanvas.overrideSorting = true;

            var view = new UGUIView(viewObject, viewCanvas, raycaster, group);
            _views.Add(view);
            return view;
        }

        /// <summary>
        /// 取本宿主当前持有的全部视图快照（诊断与测试用）。
        /// </summary>
        /// <returns>视图列表副本。</returns>
        public List<UGUIView> GetViews()
        {
            return new List<UGUIView>(_views);
        }

        /// <summary>
        /// 视图销毁时从宿主视图表移除；由 <see cref="UGUIView.Destroy"/> 回调。
        /// </summary>
        /// <param name="view">已销毁的视图。</param>
        internal void OnViewDestroyed(UGUIView view)
        {
            _views.Remove(view);
        }

        /// <summary>
        /// 创建一个子视图：按请求装载模板实例并挂到挂载槽位；槽位为空时回退到安全区节点。
        /// </summary>
        /// <param name="request">子视图装载请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>创建完成的子视图。</returns>
        public async UniTask<IUIWidgetView> CreateWidgetAsync(UIWidgetLoadRequest request, CancellationToken ct)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (string.IsNullOrEmpty(request.AssetLocation))
            {
                throw new UIException(EUIErrorCode.InvalidRequest, "UIHOST: 子视图资产位置为空。");
            }

            ct.ThrowIfCancellationRequested();
            EnsureCanvasReady();

            var parent = request.MountRoot as Transform;
            if (parent == null)
            {
                parent = _safeAreaRoot;
            }

            if (parent == null)
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UIHOST: 子视图缺少挂载槽位 '{request.TemplateId}'。");
            }

            var instance = await _viewLoader(
                new UIViewLoadRequest(request.TemplateId, _descriptor.Id, request.AssetLocation,
                    request.FromResources), ct);
            if (instance == null)
            {
                throw new UIException(EUIErrorCode.ViewAssetMissing,
                    $"UIHOST: 子视图资产缺失 '{request.AssetLocation}'。");
            }

            if (!(instance.transform is RectTransform rect))
            {
                DestroyObject(instance);
                throw new UIException(EUIErrorCode.LoadFailed,
                    $"UIHOST: 子视图资产根节点不是 RectTransform '{request.AssetLocation}'。");
            }

            if (ct.IsCancellationRequested)
            {
                DestroyObject(instance);
                throw new OperationCanceledException(ct);
            }

            instance.name = request.TemplateId;
            ApplyLayerRecursively(instance.transform, _uiLayer);
            rect.SetParent(parent, false);

            var widgetView = new UGUIWidgetView(instance, this);
            _widgets.Add(widgetView);
            return widgetView;
        }

        /// <inheritdoc />
        public void DestroyWidget(IUIWidgetView view)
        {
            if (view is UGUIWidgetView ugui)
            {
                ugui.Destroy();
                return;
            }

            view?.Destroy();
        }

        /// <summary>
        /// 取宿主当前持有的全部子视图快照（诊断与测试用）。
        /// </summary>
        /// <returns>子视图列表副本。</returns>
        public List<UGUIWidgetView> GetWidgets()
        {
            return new List<UGUIWidgetView>(_widgets);
        }

        /// <summary>
        /// 子视图销毁时从宿主表移除；由 <see cref="UGUIWidgetView.Destroy"/> 回调。
        /// </summary>
        /// <param name="view">已销毁的子视图。</param>
        internal void OnWidgetDestroyed(UGUIWidgetView view)
        {
            _widgets.Remove(view);
        }

        /// <summary>
        /// 生产视图装载器：内置资源走 Resources，其余走 AssetService。
        /// </summary>
        private static UniTask<GameObject> LoadViewAssetAsync(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (request.FromResources)
            {
                var prefab = Resources.Load<GameObject>(request.AssetLocation);
                return UniTask.FromResult(prefab != null ? UObject.Instantiate(prefab) : null);
            }

            if (!GameApp.TryGet<IAssetService>(out IAssetService assetService))
            {
                return UniTask.FromResult<GameObject>(null);
            }

            return assetService.LoadGameObjectAsync(request.AssetLocation, cancellationToken: ct);
        }

        /// <summary>
        /// 应用宿主级安全区边距。
        /// </summary>
        /// <param name="left">左侧安全边距。</param>
        /// <param name="top">顶部安全边距。</param>
        /// <param name="right">右侧安全边距。</param>
        /// <param name="bottom">底部安全边距。</param>
        public void ApplySafeArea(float left, float top, float right, float bottom)
        {
            if (_safeAreaRoot == null)
            {
                return;
            }

            _safeAreaRoot.anchorMin = Vector2.zero;
            _safeAreaRoot.anchorMax = Vector2.one;
            _safeAreaRoot.offsetMin = new Vector2(left, bottom);
            _safeAreaRoot.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>
        /// 关停宿主并销毁全部宿主对象。
        /// </summary>
        public void Shutdown()
        {
            for (var i = _widgets.Count - 1; i >= 0; i--)
            {
                DestroyObject(_widgets[i].Root);
            }

            _widgets.Clear();

            if (_canvasRoot != null)
            {
                // 认领的 UICanvas 归 UI 根所有，只销毁本宿主自建的安全区节点。
                if (_ownsCanvasRoot)
                {
                    DestroyObject(_canvasRoot.gameObject);
                }
                else if (_safeAreaRoot != null)
                {
                    DestroyObject(_safeAreaRoot.gameObject);
                }

                _canvasRoot = null;
                _safeAreaRoot = null;
                _ownsCanvasRoot = false;
            }

            if (_uiCamera != null)
            {
                if (_ownsCamera)
                {
                    DestroyObject(_uiCamera.gameObject);
                }

                _uiCamera = null;
                _ownsCamera = false;
            }

            // 认领的 EventSystem 归 UIRoot/场景所有，此处只清引用不销毁对象。
            _existingEventSystem = null;
        }

        /// <summary>
        /// 按 Editor/Player 上下文销毁宿主对象。
        /// </summary>
        private static void DestroyObject(UObject target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UObject.Destroy(target);
            }
            else
            {
                UObject.DestroyImmediate(target);
            }
        }
    }
}
