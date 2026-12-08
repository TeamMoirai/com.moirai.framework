using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;
using UnityEngine;

namespace Moirai.Atropos.UI.UGUI
{
    /// <summary>
    /// UGUI 后端工厂。
    /// </summary>
    public sealed class UGUIBackendFactory : IUIBackendFactory
    {
        private readonly Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> _viewLoader;

        /// <summary>UI 相机裁剪掩码；默认全层。</summary>
        private readonly int _uiCullingMask;

        /// <summary>UI 相机清屏方式。</summary>
        private readonly CameraClearFlags _uiClearFlags;

        /// <summary>UI 相机深度。</summary>
        private readonly float _uiCameraDepth;

        /// <summary>后端描述符；空值使用默认 OwnRoot 描述符。</summary>
        private readonly UGUIBackendDescriptor _descriptor;

        /// <summary>
        /// 构造使用生产资产装载器的 UGUI 后端工厂。
        /// </summary>
        public UGUIBackendFactory()
            : this(null, -1, CameraClearFlags.SolidColor)
        {
        }

        /// <summary>
        /// 构造带自定义视图装载器的 UGUI 后端工厂。
        /// </summary>
        /// <param name="viewLoader">视图资产装载器。</param>
        public UGUIBackendFactory(Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> viewLoader)
            : this(viewLoader, -1, CameraClearFlags.SolidColor)
        {
        }

        /// <summary>
        /// 构造带自定义视图装载器与 UI 相机参数的 UGUI 后端工厂。
        /// </summary>
        /// <param name="viewLoader">视图资产装载器。</param>
        /// <param name="uiCullingMask">UI 相机裁剪掩码。</param>
        /// <param name="uiClearFlags">UI 相机清屏方式。</param>
        public UGUIBackendFactory(Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> viewLoader,
            int uiCullingMask, CameraClearFlags uiClearFlags)
            : this(viewLoader, uiCullingMask, uiClearFlags, 0f)
        {
        }

        /// <summary>
        /// 构造带自定义视图装载器与 UI 相机参数（含深度）的 UGUI 后端工厂。
        /// </summary>
        /// <param name="viewLoader">视图资产装载器。</param>
        /// <param name="uiCullingMask">UI 相机裁剪掩码。</param>
        /// <param name="uiClearFlags">UI 相机清屏方式。</param>
        /// <param name="uiCameraDepth">UI 相机深度；须高于场景相机。</param>
        public UGUIBackendFactory(Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> viewLoader,
            int uiCullingMask, CameraClearFlags uiClearFlags, float uiCameraDepth)
        {
            _viewLoader = viewLoader;
            _uiCullingMask = uiCullingMask;
            _uiClearFlags = uiClearFlags;
            _uiCameraDepth = uiCameraDepth;
        }

        /// <summary>
        /// 构造带描述符与视图装载器的 UGUI 后端工厂（SharedRoot/Overlay 模式不需要相机参数）。
        /// </summary>
        /// <param name="descriptor">后端描述符；空值使用默认 OwnRoot 描述符。</param>
        /// <param name="viewLoader">视图资产装载器。</param>
        public UGUIBackendFactory(UGUIBackendDescriptor descriptor,
            Func<UIViewLoadRequest, CancellationToken, UniTask<GameObject>> viewLoader)
        {
            _descriptor = descriptor;
            _viewLoader = viewLoader;
        }

        /// <inheritdoc />
        public IUIBackend Create()
        {
            if (_descriptor != null)
            {
                return new UGUIBackend(_descriptor, _viewLoader, _uiCullingMask, _uiClearFlags, _uiCameraDepth);
            }

            return new UGUIBackend(new UGUIBackendDescriptor(), _viewLoader, _uiCullingMask, _uiClearFlags,
                _uiCameraDepth);
        }
    }
}
