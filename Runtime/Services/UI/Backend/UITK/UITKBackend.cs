using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using UnityEngine.UIElements;

namespace Moirai.Atropos.UI.UITK
{
    /// <summary>
    /// UITK 后端：独立 UI Toolkit 宿主（UIDocument + PanelSettings），不依赖 UGUI Root/Camera/EventSystem。
    /// </summary>
    public sealed class UITKBackend : IUIBackend, IUILayerAware, IUIHostProvider
    {
        /// <summary>后端描述符。</summary>
        private readonly UITKBackendDescriptor _descriptor;

        /// <summary>宿主实例。</summary>
        private UITKHost _host;

        /// <summary>后端级交互压制位。</summary>
        private bool _interactionBlocked;

        /// <summary>视图内容装载器。</summary>
        private readonly Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> _viewLoader;

        /// <summary>共享面板配置；空值由宿主创建。</summary>
        private readonly PanelSettings _panelSettings;

        /// <summary>宿主与文档壳所在层。</summary>
        private int _uiLayer = 5;

        /// <summary>
        /// 构造 UITK 后端。
        /// </summary>
        /// <param name="descriptor">UITK 后端描述符。</param>
        public UITKBackend(UITKBackendDescriptor descriptor)
            : this(descriptor, null, null)
        {
        }

        /// <summary>
        /// 构造 UITK 后端，可注入视图内容装载器。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        /// <param name="viewLoader">视图内容装载器；空值使用生产装载器。</param>
        public UITKBackend(UITKBackendDescriptor descriptor,
            Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> viewLoader)
            : this(descriptor, viewLoader, null)
        {
        }

        /// <summary>
        /// 构造 UITK 后端，可注入视图装载器与共享面板配置。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        /// <param name="viewLoader">视图内容装载器；空值使用生产装载器。</param>
        /// <param name="panelSettings">共享面板配置；空值由宿主创建。</param>
        public UITKBackend(UITKBackendDescriptor descriptor,
            Func<UIViewLoadRequest, CancellationToken, UniTask<VisualElement>> viewLoader,
            PanelSettings panelSettings)
        {
            _descriptor = descriptor ?? new UITKBackendDescriptor();
            _viewLoader = viewLoader;
            _panelSettings = panelSettings;
        }

        /// <inheritdoc />
        public void SetUILayer(int layer)
        {
            _uiLayer = layer < 0 ? 0 : layer > 31 ? 31 : layer;
            if (_host != null)
            {
                _host.UILayer = _uiLayer;
            }
        }

        /// <summary>获取后端描述符。</summary>
        public IUIBackendDescriptor Descriptor => _descriptor;

        /// <summary>获取当前宿主；未初始化为 <c>null</c>。</summary>
        public UITKHost Host => _host;

        /// <inheritdoc />
        IUIHost IUIHostProvider.Host => _host;

        /// <summary>
        /// 初始化 UITK 后端：创建并初始化宿主。
        /// </summary>
        /// <returns>初始化结果错误码。</returns>
        public EUIErrorCode Initialize()
        {
            if (_host == null)
            {
                _host = new UITKHost(_descriptor, _viewLoader, _panelSettings, _uiLayer);
            }

            return _host.Initialize().ErrorCode;
        }

        /// <summary>
        /// 创建或返回宿主。
        /// </summary>
        /// <returns>宿主实例。</returns>
        public IUIHost CreateHost()
        {
            if (_host == null)
            {
                Initialize();
            }

            return _host;
        }

        /// <summary>
        /// 装载视图。
        /// </summary>
        /// <param name="request">视图装载请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>装载完成的视图。</returns>
        public async UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (_host == null)
            {
                Initialize();
            }

            return await _host.CreateView(request, ct);
        }

        /// <summary>当前后端级交互压制位。</summary>
        public bool IsInteractionBlocked => _interactionBlocked;

        /// <inheritdoc />
        /// <remarks>
        /// UITK 后端账本之外的自有元素仅宿主根容器（无独立交互面）；本调用先记录压制位供宿主扩展元素查询，
        /// 窗口视图仍由账本逐窗下压（<see cref="UITKView.SetInteractable"/>）。
        /// </remarks>
        public void SetInteractionBlocked(bool isBlocked)
        {
            _interactionBlocked = isBlocked;
        }

        /// <summary>
        /// 关停后端并销毁宿主。
        /// </summary>
        public void Shutdown()
        {
            if (_host != null)
            {
                _host.Shutdown();
                _host = null;
            }
        }
    }
}
