using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.Asset;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using UnityEngine;
using UnityEngine.UIElements;
using UObject = UnityEngine.Object;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>
    /// UITK 独立窗口宿主：自建根对象与共享面板配置，每个视图持有独立 UIDocument。
    /// </summary>
    // ReSharper disable once InconsistentNaming
    public sealed class UITKHost : IUIHost, IUIWidgetHost
    {
        /// <summary>后端描述符；宿主接入模式决定要不要挂到 UI 根下。</summary>
        private readonly UITKBackendDescriptor _descriptor;

        /// <summary>视图内容装载器；生产默认走 Moirai AssetService/Resources。</summary>
        private readonly Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> _viewLoader;

        /// <summary>宿主根对象。</summary>
        private GameObject _root;

        /// <summary>共享面板配置。</summary>
        private PanelSettings _panelSettings;

        /// <summary>是否允许宿主在未注入面板配置时自行解析或创建。</summary>
        private readonly bool _ownsPanelSettings;

        /// <summary>当前面板配置实例是否由宿主创建（关停时销毁）。</summary>
        private bool _isPanelSettingsOwned;

        /// <summary>宿主与文档壳所在层。</summary>
        private int _uiLayer;

        /// <summary>宿主当前持有的子视图；销毁时逐个移出。</summary>
        private readonly List<UITKWidgetView> _widgets = new List<UITKWidgetView>(8);

        /// <summary>获取或设置宿主与文档壳所在层；须被 UI 相机 culling mask 包含。</summary>
        public int UILayer
        {
            get => _uiLayer;
            set
            {
                _uiLayer = value < 0 ? 0 : value > 31 ? 31 : value;
                if (_root == null)
                {
                    return;
                }

                _root.layer = _uiLayer;
                for (var i = 0; i < _root.transform.childCount; i++)
                {
                    _root.transform.GetChild(i).gameObject.layer = _uiLayer;
                }
            }
        }

        /// <summary>
        /// 构造 UITK 宿主。
        /// </summary>
        /// <param name="descriptor">UITK 后端描述符。</param>
        public UITKHost(UITKBackendDescriptor descriptor)
            : this(descriptor, null, null, 5)
        {
        }

        /// <summary>
        /// 构造 UITK 宿主，可注入内容装载器与面板配置。
        /// </summary>
        /// <param name="descriptor">UITK 后端描述符。</param>
        /// <param name="viewLoader">视图内容装载器；空值使用生产装载器。</param>
        /// <param name="panelSettings">共享面板配置；空值由宿主创建。</param>
        public UITKHost(UITKBackendDescriptor descriptor,
            Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> viewLoader,
            PanelSettings panelSettings)
            : this(descriptor, viewLoader, panelSettings, 5)
        {
        }

        /// <summary>
        /// 构造 UITK 宿主，可注入内容装载器、面板配置与 UI 层。
        /// </summary>
        /// <param name="descriptor">UITK 后端描述符。</param>
        /// <param name="viewLoader">视图内容装载器；空值使用生产装载器。</param>
        /// <param name="panelSettings">共享面板配置；空值由宿主创建。</param>
        /// <param name="uiLayer">宿主与文档壳所在层。</param>
        public UITKHost(UITKBackendDescriptor descriptor,
            Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> viewLoader,
            PanelSettings panelSettings, int uiLayer)
        {
            if (descriptor == null)
            {
                throw new ArgumentNullException(nameof(descriptor));
            }

            _descriptor = descriptor;
            _viewLoader = viewLoader ?? LoadViewContentAsync;
            _panelSettings = panelSettings;
            _ownsPanelSettings = panelSettings == null;
            _isPanelSettingsOwned = panelSettings == null;
            _uiLayer = uiLayer < 0 ? 0 : uiLayer > 31 ? 31 : uiLayer;
        }

        /// <summary>获取共享面板配置；未初始化为 <c>null</c>。</summary>
        public PanelSettings PanelSettings => _panelSettings;

        /// <summary>获取宿主根对象；未初始化为 <c>null</c>。</summary>
        public GameObject Root => _root;

        /// <summary>
        /// 初始化宿主根与面板配置；幂等。
        /// </summary>
        /// <returns>初始化结果。</returns>
        public UIHostInitializeResult Initialize()
        {
            if (_root != null)
            {
                return new UIHostInitializeResult(EUIErrorCode.None);
            }

            if (_panelSettings == null)
            {
                if (!_ownsPanelSettings)
                {
                    return new UIHostInitializeResult(EUIErrorCode.BackendUnavailable);
                }

#if UNITY_EDITOR
                if (Application.isPlaying)
                {
                    _panelSettings = UITKPanelSettingsUtility.EnsureDefaultPanelSettings();
                    _isPanelSettingsOwned = false;
                }
#endif

                if (_panelSettings == null)
                {
                    _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
                    _isPanelSettingsOwned = true;
                }
            }
#if UNITY_EDITOR
            else if (Application.isPlaying && _panelSettings.themeStyleSheet == null
                     && UnityEditor.EditorUtility.IsPersistent(_panelSettings))
            {
                UITKPanelSettingsUtility.EnsureThemeConfigured(_panelSettings,
                    UITKPanelSettingsUtility.SETTINGS_FOLDER);
            }
#endif

            _root = new GameObject("UITKHost");
            _root.layer = _uiLayer;
            TryAttachToSceneRoot();
            return new UIHostInitializeResult(EUIErrorCode.None);
        }

        /// <summary>
        /// 按宿主接入模式把自有根挂到 UI 根下统一编组：Auto 缺根时兜底新建，SharedRoot/Overlay 只认领，OwnRoot 不挂。
        /// </summary>
        private void TryAttachToSceneRoot()
        {
            if (_root == null || _root.transform.parent != null)
            {
                return;
            }

            if (_descriptor.HostMode == EUIHostMode.OwnRoot)
            {
                return;
            }

            var sceneRoot = _descriptor.HostMode == EUIHostMode.Auto
                ? UIRootBinding.ResolveOrCreate()
                : UIRootBinding.TryResolve();
            if (sceneRoot != null)
            {
                _root.transform.SetParent(sceneRoot, false);
            }
        }

        /// <summary>
        /// 创建视图：每窗独立文档壳，真实装载内容并应用独立排序。
        /// </summary>
        /// <param name="request">视图装载请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>装载完成的视图。</returns>
        public async UniTask<UITKView> CreateView(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (_root == null)
            {
                var result = Initialize();
                if (!result.IsSuccess)
                {
                    throw new UIException(result.ErrorCode, "UIHOST: UITK 面板配置不可用。");
                }
            }

            TryAttachToSceneRoot();
            var content = await _viewLoader(request, ct);
            ct.ThrowIfCancellationRequested();
            if (content == null)
            {
                throw new UIException(EUIErrorCode.ViewAssetMissing,
                    $"UIHOST: 视图资产缺失 '{request.AssetLocation}'。");
            }

            content.style.flexGrow = 1f;
            var shell = new GameObject(request.WindowId, typeof(RectTransform));
            shell.layer = _uiLayer;
            shell.transform.SetParent(_root.transform, false);
            shell.SetActive(false);
            var document = shell.AddComponent<UIDocument>();
            document.panelSettings = _panelSettings;
            document.sortingOrder = 0;
            shell.SetActive(true);

            var documentRoot = document.rootVisualElement;
            if (documentRoot == null)
            {
                DestroyObject(shell);
                throw new UIException(EUIErrorCode.LoadFailed,
                    $"UIHOST: UITK 文档根未就绪 '{request.WindowId}'。");
            }

            var viewRoot = new VisualElement { name = request.WindowId };
            viewRoot.style.flexGrow = 1f;
            viewRoot.style.display = DisplayStyle.Flex;
            viewRoot.Add(content);
            var pickingElement = CreatePickingElement(request.WindowId + "_Picking");
            viewRoot.Add(pickingElement);
            documentRoot.Add(viewRoot);
            return new UITKView(shell, viewRoot, pickingElement, document);
        }

        /// <summary>
        /// 创建默认放行内容、关闭交互时拦截底层的拾取层。
        /// </summary>
        /// <param name="name">拾取层名称。</param>
        /// <returns>拾取层。</returns>
        private static VisualElement CreatePickingElement(string name)
        {
            var element = new VisualElement { name = name };
            element.style.display = DisplayStyle.Flex;
            element.style.position = Position.Absolute;
            element.style.top = 0f;
            element.style.right = 0f;
            element.style.bottom = 0f;
            element.style.left = 0f;
            element.pickingMode = PickingMode.Ignore;
            return element;
        }

        /// <summary>
        /// 生产内容装载器：内置资源走 Resources，其余走 Moirai AssetService。
        /// </summary>
        /// <param name="request">视图装载请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>实例化后的视图内容；资产缺失时返回 <c>null</c>。</returns>
        private static async UniTask<VisualElement> LoadViewContentAsync(UIViewLoadRequest request,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            VisualTreeAsset tree;
            if (request.FromResources)
            {
                tree = Resources.Load<VisualTreeAsset>(request.AssetLocation);
            }
            else
            {
                tree = GameApp.TryGet<IAssetService>(out IAssetService assetService)
                    ? await assetService.TryLoadAssetAsync<VisualTreeAsset>(request.AssetLocation, ct)
                    : null;
            }

            ct.ThrowIfCancellationRequested();
            return tree != null ? tree.Instantiate() : null;
        }

        /// <summary>
        /// 创建子视图：装载模板内容并挂到请求指定槽位。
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

            if (!(request.MountRoot is VisualElement parent))
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UIHOST: 子视图缺少挂载槽位 '{request.TemplateId}'。");
            }

            ct.ThrowIfCancellationRequested();
            var content = await _viewLoader(
                new UIViewLoadRequest(request.TemplateId, _descriptor.Id, request.AssetLocation,
                    request.FromResources), ct);
            ct.ThrowIfCancellationRequested();
            if (content == null)
            {
                throw new UIException(EUIErrorCode.ViewAssetMissing,
                    $"UIHOST: 子视图资产缺失 '{request.AssetLocation}'。");
            }

            content.name = request.TemplateId;
            content.style.flexGrow = 1f;
            parent.Add(content);

            var widgetView = new UITKWidgetView(content, this);
            _widgets.Add(widgetView);
            return widgetView;
        }

        /// <inheritdoc />
        public void DestroyWidget(IUIWidgetView view)
        {
            view?.Destroy();
        }

        /// <summary>
        /// 获取宿主当前持有的全部子视图快照（诊断与测试用）。
        /// </summary>
        /// <returns>子视图列表副本。</returns>
        public List<UITKWidgetView> GetWidgets()
        {
            return new List<UITKWidgetView>(_widgets);
        }

        /// <summary>
        /// 子视图销毁时从宿主表移除；由 <see cref="UITKWidgetView.Destroy"/> 回调。
        /// </summary>
        /// <param name="view">已销毁的子视图。</param>
        internal void OnWidgetDestroyed(UITKWidgetView view)
        {
            _widgets.Remove(view);
        }

        /// <summary>
        /// 应用宿主级安全区边距到全部已创建视图。
        /// </summary>
        /// <param name="left">左侧安全边距。</param>
        /// <param name="top">顶部安全边距。</param>
        /// <param name="right">右侧安全边距。</param>
        /// <param name="bottom">底部安全边距。</param>
        public void ApplySafeArea(float left, float top, float right, float bottom)
        {
            if (_root == null)
            {
                return;
            }

            for (var i = 0; i < _root.transform.childCount; i++)
            {
                var document = _root.transform.GetChild(i).GetComponent<UIDocument>();
                var root = document != null ? document.rootVisualElement : null;
                if (root == null || root.childCount == 0)
                {
                    continue;
                }

                var viewRoot = root[0];
                viewRoot.style.marginLeft = left;
                viewRoot.style.marginTop = top;
                viewRoot.style.marginRight = right;
                viewRoot.style.marginBottom = bottom;
            }
        }

        /// <summary>
        /// 关停宿主并销毁全部宿主对象。
        /// </summary>
        public void Shutdown()
        {
            _widgets.Clear();
            if (_root != null)
            {
                DestroyObject(_root);
                _root = null;
            }

            if (_panelSettings != null)
            {
                if (_isPanelSettingsOwned)
                {
                    DestroyObject(_panelSettings);
                }

                _panelSettings = null;
            }
        }

        /// <summary>
        /// 按 Editor/Player 上下文销毁宿主对象。
        /// </summary>
        /// <param name="target">目标对象。</param>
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
