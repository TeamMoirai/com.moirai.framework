using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using FairyGUI;
using Moirai.Atropos.UI;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using UnityEngine;

namespace Moirai.Plugin.FairyGUI
{
    /// <summary>
    /// FairyGUI 宿主：使用全局 GRoot/Stage，承载窗口视图并按逻辑深度排序。
    /// </summary>
    /// <remarks>
    /// UI 根经 <c>UIRootBinding</c> 三档解析（绑定 → 同名场景根 → 兜底新建），Stage 挂到该根下统一编组；
    /// 宿主接入模式为 <c>OwnRoot</c> 时不挂根，保持全局 Stage。<br />
    /// FairyGUI 的 Stage 为 DontDestroyOnLoad 全局单例，关停只释放视图并从 UI 根摘除 Stage。
    /// </remarks>
    public sealed class FairyGUIHost : IUIHost, IUIWidgetHost
    {
        /// <summary>后端描述符。</summary>
        private readonly FairyGUIBackendDescriptor _descriptor;

        /// <summary>视图装载器；测试可注入。</summary>
        private readonly Func<UIViewLoadRequest, CancellationToken, UniTask<GObject>> _viewLoader;

        /// <summary>当前窗口视图。</summary>
        private readonly List<FairyGUIView> _views = new List<FairyGUIView>(8);

        /// <summary>宿主当前持有的子视图；销毁时逐个移出。</summary>
        private readonly List<FairyGUIWidgetView> _widgets = new List<FairyGUIWidgetView>(8);

        /// <summary>全局根。</summary>
        private GRoot _root;

        /// <summary>全局舞台。</summary>
        private Stage _stage;

        /// <summary>Stage 是否被本宿主挂到场景根。</summary>
        private bool _attachedToSceneRoot;

        /// <summary>
        /// 构造宿主。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        public FairyGUIHost(FairyGUIBackendDescriptor descriptor)
            : this(descriptor, null)
        {
        }

        /// <summary>
        /// 构造宿主，可注入视图装载器。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        /// <param name="viewLoader">视图装载器；空值使用包路径装载。</param>
        public FairyGUIHost(FairyGUIBackendDescriptor descriptor,
            Func<UIViewLoadRequest, CancellationToken, UniTask<GObject>> viewLoader)
        {
            _descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
            _viewLoader = viewLoader ?? LoadViewContentAsync;
        }

        /// <summary>获取全局根；未初始化为 <c>null</c>。</summary>
        public GRoot Root => _root;

        /// <summary>获取全局舞台；未初始化为 <c>null</c>。</summary>
        public Stage Stage => _stage;

        /// <summary>
        /// 初始化宿主的 GRoot/Stage 并挂到场景 UI 根。
        /// </summary>
        /// <returns>初始化结果。</returns>
        public UIHostInitializeResult Initialize()
        {
            if (_root != null)
            {
                return new UIHostInitializeResult(EUIErrorCode.None);
            }

            _root = GRoot.inst;
            _stage = Stage.inst;
            TryAttachToSceneRoot();
            return new UIHostInitializeResult(EUIErrorCode.None);
        }

        /// <summary>
        /// 创建视图：装载 FairyGUI 组件并挂到 GRoot。
        /// </summary>
        /// <param name="request">视图装载请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>装载完成的视图。</returns>
        public async UniTask<FairyGUIView> CreateView(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (_root == null)
            {
                var result = Initialize();
                if (!result.IsSuccess)
                {
                    throw new UIException(result.ErrorCode, "UIHOST: FairyGUI 宿主初始化失败。");
                }
            }

            TryAttachToSceneRoot();
            var content = await _viewLoader(request, ct);
            ct.ThrowIfCancellationRequested();
            if (content == null)
            {
                throw new UIException(EUIErrorCode.ViewAssetMissing,
                    $"UIHOST: FairyGUI 视图资产缺失 '{request.AssetLocation}'。");
            }

            _root.AddChild(content);
            content.SetXY(0f, 0f);
            var view = new FairyGUIView(content, this);
            _views.Add(view);
            ApplyDepthOrder();
            return view;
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

            ct.ThrowIfCancellationRequested();
            if (_root == null)
            {
                var result = Initialize();
                if (!result.IsSuccess)
                {
                    throw new UIException(result.ErrorCode, "UIHOST: FairyGUI 宿主初始化失败。");
                }
            }

            var parent = request.MountRoot as GComponent ?? _root;
            if (parent == null)
            {
                throw new UIException(EUIErrorCode.InvalidRequest,
                    $"UIHOST: 子视图缺少挂载槽位 '{request.TemplateId}'。");
            }

            var content = await _viewLoader(
                new UIViewLoadRequest(request.TemplateId, _descriptor.Id, request.AssetLocation,
                    request.FromResources), ct);
            ct.ThrowIfCancellationRequested();
            if (content == null)
            {
                throw new UIException(EUIErrorCode.ViewAssetMissing,
                    $"UIHOST: 子视图资产缺失 '{request.AssetLocation}'。");
            }

            parent.AddChild(content);
            content.SetXY(0f, 0f);

            var widgetView = new FairyGUIWidgetView(content, this);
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
        public List<FairyGUIWidgetView> GetWidgets()
        {
            return new List<FairyGUIWidgetView>(_widgets);
        }

        /// <summary>
        /// 子视图销毁时从宿主表移除；由 <see cref="FairyGUIWidgetView.Destroy"/> 回调。
        /// </summary>
        /// <param name="view">已销毁的子视图。</param>
        internal void OnWidgetDestroyed(FairyGUIWidgetView view)
        {
            _widgets.Remove(view);
        }

        /// <summary>
        /// 从视图表移除；由视图销毁回调。
        /// </summary>
        /// <param name="view">已销毁视图。</param>
        internal void RemoveView(FairyGUIView view)
        {
            _views.Remove(view);
        }

        /// <summary>
        /// 按逻辑深度重排 GRoot 子项并写 sortingOrder。
        /// </summary>
        internal void ApplyDepthOrder()
        {
            _views.Sort(static (left, right) => left.Depth.CompareTo(right.Depth));
            for (var i = 0; i < _views.Count; i++)
            {
                var view = _views[i];
                var content = view.Content;
                if (content == null)
                {
                    continue;
                }

                if (_root.GetChildIndex(content) >= 0)
                {
                    _root.SetChildIndex(content, i);
                }

                content.sortingOrder = view.Depth;
            }
        }

        /// <inheritdoc />
        /// <remarks>FairyGUI 由 GRoot 统一缩放，安全区暂不额外偏移。</remarks>
        public void ApplySafeArea(float left, float top, float right, float bottom)
        {
        }

        /// <summary>
        /// 关停宿主：释放全部视图并从场景根摘除 Stage。
        /// </summary>
        public void Shutdown()
        {
            for (var i = _widgets.Count - 1; i >= 0; i--)
            {
                _widgets[i].Destroy();
            }
            _widgets.Clear();
            for (var i = _views.Count - 1; i >= 0; i--)
            {
                _views[i].DestroyInternal();
            }

            _views.Clear();
            if (_attachedToSceneRoot && _stage != null && _stage.gameObject != null)
            {
                _stage.gameObject.transform.SetParent(null, true);
            }

            _attachedToSceneRoot = false;
            _root = null;
            _stage = null;
        }

        /// <summary>
        /// 按宿主接入模式把 Stage 挂到 UI 根下统一编组：Auto 缺根时兜底新建，SharedRoot/Overlay 只认领，OwnRoot 不挂。
        /// </summary>
        private void TryAttachToSceneRoot()
        {
            if (_stage == null || _stage.gameObject == null)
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
            if (sceneRoot == null)
            {
                return;
            }

            if (_stage.gameObject.transform.parent != sceneRoot)
            {
                // FairyGUI Stage 用世界坐标映射到自有相机；挂到 UI 根时必须保持世界变换，
                // 否则父节点的位移/缩放会把整个 UI 推出相机视野。
                _stage.gameObject.transform.SetParent(sceneRoot, true);
            }

            _attachedToSceneRoot = true;
        }

        /// <summary>
        /// 按 <c>包路径#组件名</c> 或 <c>包路径</c> + 窗口标识装载组件。
        /// </summary>
        private UniTask<GObject> LoadViewContentAsync(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var location = request.AssetLocation;
            if (string.IsNullOrEmpty(location))
            {
                throw new UIException(EUIErrorCode.ViewAssetMissing, "UIHOST: FairyGUI 包路径为空。");
            }

            var packagePath = NormalizePackagePath(location);
            var resourceName = request.WindowId;
            var separator = location.LastIndexOf('#');
            if (separator > 0)
            {
                packagePath = NormalizePackagePath(location.Substring(0, separator));
                resourceName = location.Substring(separator + 1);
            }

            UIPackage package;
            try
            {
                package = UIPackage.AddPackage(packagePath);
            }
            catch (Exception)
            {
                package = null;
            }

            if (package == null)
            {
                throw new UIException(EUIErrorCode.ViewAssetMissing,
                    $"UIHOST: FairyGUI 包装载失败 '{packagePath}'。");
            }

            var content = CreateObject(package, resourceName);
            if (content == null)
            {
                throw new UIException(EUIErrorCode.ViewAssetMissing,
                    $"UIHOST: FairyGUI 组件不存在 '{package.name}/{resourceName}'。");
            }

            return UniTask.FromResult(content);
        }

        /// <summary>
        /// 把 Unity 资产路径归一成 FairyGUI 的资源路径（Resources 相对、去掉 _fui.bytes）。
        /// </summary>
        /// <param name="location">资产地址。</param>
        /// <returns>FairyGUI 包路径。</returns>
        private static string NormalizePackagePath(string location)
        {
            const string resourcesMarker = "/Resources/";
            var markerIndex = location.IndexOf(resourcesMarker, StringComparison.Ordinal);
            if (!location.StartsWith("Assets/", StringComparison.Ordinal) || markerIndex < 0)
            {
                return location;
            }

            var path = location.Substring(markerIndex + resourcesMarker.Length).Replace('\\', '/');
            const string packageSuffix = "_fui.bytes";
            return path.EndsWith(packageSuffix, StringComparison.OrdinalIgnoreCase)
                ? path.Substring(0, path.Length - packageSuffix.Length)
                : path;
        }

        /// <summary>
        /// 按名称创建组件；匹配不到时按不区分大小写回退，兼容配置表小写标识。
        /// </summary>
        /// <param name="package">已装载的包。</param>
        /// <param name="resourceName">组件名。</param>
        /// <returns>组件实例；不存在为 <c>null</c>。</returns>
        private static GObject CreateObject(UIPackage package, string resourceName)
        {
            var items = package.GetItems();
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.type == PackageItemType.Component
                    && string.Equals(item.name, resourceName, StringComparison.Ordinal))
                {
                    return CreateObjectSafe(package, item.name);
                }
            }

            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.type == PackageItemType.Component
                    && string.Equals(item.name, resourceName, StringComparison.OrdinalIgnoreCase))
                {
                    return CreateObjectSafe(package, item.name);
                }
            }

            return null;
        }

        /// <summary>
        /// 把 FairyGUI 创建异常收敛为 <c>null</c>，由调用方统一报结构化缺失。
        /// </summary>
        private static GObject CreateObjectSafe(UIPackage package, string resourceName)
        {
            try
            {
                return UIPackage.CreateObject(package.name, resourceName);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
