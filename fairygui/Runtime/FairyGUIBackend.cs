using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using FairyGUI;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Plugin.FairyGUI
{
    /// <summary>
    /// FairyGUI 后端：使用全局 GRoot/Stage 宿主，按包路径装载窗口组件。
    /// </summary>
    /// <remarks>
    /// <c>AssetLocation</c> 支持 <c>包路径#组件名</c>；不含 <c>#</c> 时包路径为 <c>AssetLocation</c>、组件名为窗口标识。<br />
    /// 包经 <see cref="UIPackage.AddPackage(string)"/> 装载（Resources/编辑器路径）。
    /// </remarks>
    public sealed class FairyGUIBackend : IUIBackend
    {
        /// <summary>后端描述符。</summary>
        private readonly FairyGUIBackendDescriptor _descriptor;

        /// <summary>视图装载器；测试可注入。</summary>
        private readonly Func<UIViewLoadRequest, CancellationToken, UniTask<GObject>> _viewLoader;

        /// <summary>宿主实例。</summary>
        private FairyGUIHost _host;

        /// <summary>后端级交互压制位。</summary>
        private bool _interactionBlocked;

        /// <summary>
        /// 构造 FairyGUI 后端。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        public FairyGUIBackend(FairyGUIBackendDescriptor descriptor)
            : this(descriptor, null)
        {
        }

        /// <summary>
        /// 构造 FairyGUI 后端，可注入视图装载器。
        /// </summary>
        /// <param name="descriptor">后端描述符。</param>
        /// <param name="viewLoader">视图装载器；空值使用包路径装载。</param>
        public FairyGUIBackend(FairyGUIBackendDescriptor descriptor,
            Func<UIViewLoadRequest, CancellationToken, UniTask<GObject>> viewLoader)
        {
            _descriptor = descriptor ?? new FairyGUIBackendDescriptor();
            _viewLoader = viewLoader;
        }

        /// <summary>获取后端描述符。</summary>
        public IUIBackendDescriptor Descriptor => _descriptor;

        /// <summary>获取当前宿主；未初始化为 <c>null</c>。</summary>
        public FairyGUIHost Host => _host;

        /// <summary>
        /// 初始化后端：创建 GRoot/Stage 宿主。
        /// </summary>
        /// <returns>初始化结果错误码。</returns>
        public EUIErrorCode Initialize()
        {
            if (_host == null)
            {
                _host = new FairyGUIHost(_descriptor, _viewLoader);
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
        /// 装载视图：按包路径与组件名创建 FairyGUI 对象。
        /// </summary>
        /// <param name="request">视图装载请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>装载完成的视图。</returns>
        public async UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (_host == null)
            {
                var error = Initialize();
                if (error != EUIErrorCode.None)
                {
                    throw new UIException(error, "FAIRYGUI: 宿主初始化失败。");
                }
            }

            return await _host.CreateView(request, ct);
        }

        /// <summary>当前后端级交互压制位。</summary>
        public bool IsInteractionBlocked => _interactionBlocked;

        /// <inheritdoc />
        /// <remarks>窗口交互由账本逐窗下压；此处记录压制位供后端自有元素查询。</remarks>
        public void SetInteractionBlocked(bool isBlocked)
        {
            _interactionBlocked = isBlocked;
        }

        /// <summary>
        /// 关停后端并释放宿主视图。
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
