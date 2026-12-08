using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using UnityEngine;

namespace Moirai.Atropos.UI.UGUI
{
    /// <summary>
    /// UGUI 后端：初始化独立宿主、装载视图并负责关停。
    /// </summary>
    public sealed class UGUIBackend : IUIBackend, IUILayerAware, IUIViewCamera, IUIHostProvider
    {
        /// <summary>后端描述符。</summary>
        private readonly UGUIBackendDescriptor _descriptor;

        /// <summary>宿主实例。</summary>
        private UGUIHost _host;

        /// <summary>视图资产装载器；空值使用生产装载器。</summary>
        private readonly Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> _viewLoader;

        /// <summary>UI 相机裁剪掩码。</summary>
        private readonly int _uiCullingMask;

        /// <summary>UI 相机清屏方式。</summary>
        private readonly CameraClearFlags _uiClearFlags;

        /// <summary>UI 相机深度。</summary>
        private readonly float _uiCameraDepth;

        /// <summary>后端级交互压制位。</summary>
        private bool _interactionBlocked;

        /// <summary>所有 UI 对象统一使用的层。</summary>
        private int _uiLayer = 5;

        /// <summary>
        /// 构造 UGUI 后端。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        public UGUIBackend(UGUIBackendDescriptor descriptor)
            : this(descriptor, null, -1, CameraClearFlags.SolidColor)
        {
        }

        /// <summary>
        /// 构造 UGUI 后端，可注入视图装载器用于隔离测试或宿主定制。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        /// <param name="viewLoader">视图资产装载器；空值使用生产装载器。</param>
        public UGUIBackend(UGUIBackendDescriptor descriptor,
            Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> viewLoader)
            : this(descriptor, viewLoader, -1, CameraClearFlags.SolidColor)
        {
        }

        /// <summary>
        /// 构造 UGUI 后端，可指定 UI 相机裁剪掩码与清屏方式。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        /// <param name="viewLoader">视图资产装载器；空值使用生产装载器。</param>
        /// <param name="uiCullingMask">UI 相机裁剪掩码。</param>
        /// <param name="uiClearFlags">UI 相机清屏方式。</param>
        /// <param name="uiCameraDepth">UI 相机深度；须高于场景相机，宿主并列相机时序才确定。</param>
        public UGUIBackend(UGUIBackendDescriptor descriptor,
            Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> viewLoader,
            int uiCullingMask, CameraClearFlags uiClearFlags, float uiCameraDepth = 0f)
        {
            _descriptor = descriptor ?? new UGUIBackendDescriptor();
            _viewLoader = viewLoader;
            _uiCullingMask = uiCullingMask;
            _uiClearFlags = uiClearFlags;
            _uiCameraDepth = uiCameraDepth;
        }

        /// <summary>获取当前宿主；未初始化为 <c>null</c>。</summary>
        public UGUIHost Host => _host;

        /// <inheritdoc />
        Camera IUIViewCamera.Camera => _host != null ? _host.UICamera : null;

        /// <inheritdoc />
        IUIHost IUIHostProvider.Host => _host;

        /// <summary>获取后端描述符。</summary>
        public IUIBackendDescriptor Descriptor => _descriptor;

        /// <inheritdoc />
        public void SetUILayer(int layer)
        {
            _uiLayer = layer < 0 ? 0 : layer > 31 ? 31 : layer;
            if (_host != null)
            {
                _host.UILayer = _uiLayer;
            }
        }

        /// <summary>
        /// 初始化后端：创建并初始化宿主。
        /// </summary>
        /// <returns>初始化结果错误码。</returns>
        public EUIErrorCode Initialize()
        {
            if (_host == null)
            {
                _host = new UGUIHost(_descriptor, _viewLoader, _uiCullingMask, _uiClearFlags, _uiCameraDepth);
                _host.UILayer = _uiLayer;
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
        /// 装载一个视图。
        /// </summary>
        /// <param name="request">视图装载请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>装载完成的视图。</returns>
        public async UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct)
        {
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
        /// UGUI 后端账本之外的自有元素仅根容器（Canvas/安全区），无独立交互面；
        /// 本调用先记录压制位供宿主扩展元素查询，窗口视图仍由账本逐窗下压。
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
