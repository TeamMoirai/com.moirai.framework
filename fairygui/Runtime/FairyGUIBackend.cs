using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.FairyGUI
{
    /// <summary>
    /// FairyGUI 后端：独立 GRoot/Stage 宿主，只依赖官方运行库（使用方自行安装）。
    /// </summary>
    /// <remarks>
    /// 探测不可用时全部入口返回结构化失败（<see cref="EUIErrorCode.BackendUnavailable"/>）；
    /// 探测结果在后端实例内缓存，不进每帧路径。GRoot/Stage 宿主实现前保持不可用。
    /// </remarks>
    public sealed class FairyGUIBackend : IUIBackend
    {
        /// <summary>后端描述符。</summary>
        private readonly FairyGUIBackendDescriptor _descriptor;

        /// <summary>运行库探测。</summary>
        private readonly IFairyGUIRuntimeProbe _probe;

        /// <summary>可用性缓存。</summary>
        private bool? _available;

        /// <summary>后端级交互压制位。</summary>
        private bool _interactionBlocked;

        /// <summary>
        /// 构造 FairyGUI 后端。
        /// </summary>
        /// <param name="descriptor">FairyGUI 后端描述符。</param>
        /// <param name="probe">运行库探测（生产注入 FairyGUIAssemblyProbe，测试注入可控探针）。</param>
        public FairyGUIBackend(FairyGUIBackendDescriptor descriptor, IFairyGUIRuntimeProbe probe)
        {
            _descriptor = descriptor ?? new FairyGUIBackendDescriptor();
            _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        }

        /// <summary>获取后端描述符。</summary>
        public IUIBackendDescriptor Descriptor => _descriptor;

        /// <summary>获取运行库可用性（缓存口径）。</summary>
        public bool IsRuntimeAvailable
        {
            get
            {
                if (!_available.HasValue)
                {
                    _available = _probe.IsAvailable;
                }

                return _available.Value;
            }
        }

        /// <summary>初始化后端：探测不可用即结构化失败。</summary>
        /// <returns>初始化结果错误码。</returns>
        public EUIErrorCode Initialize()
        {
            // 运行库存在也不代表宿主已实现；实现前保持不可用，避免假就绪。
            return EUIErrorCode.BackendUnavailable;
        }

        /// <summary>创建宿主；探测不可用或未初始化时返回失败而非抛异常。</summary>
        /// <returns>宿主实例；不可用时为 <c>null</c>。</returns>
        public IUIHost CreateHost()
        {
            return null;
        }

        /// <summary>装载视图；探测不可用即失败。</summary>
        /// <param name="request">视图装载请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>装载完成的视图。</returns>
        public UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct)
        {
            throw new UIException(EUIErrorCode.BackendUnavailable,
                $"FAIRYGUI: 宿主尚未实现，无法装载 '{request.WindowId}'。");
        }

        /// <summary>当前后端级交互压制位。</summary>
        public bool IsInteractionBlocked => _interactionBlocked;

        /// <inheritdoc />
        /// <remarks>
        /// 宿主未实现前仅记录压制位供查询；GRoot 宿主落地后用于压制账本之外的 GRoot 自有元素，
        /// 窗口视图届时仍由账本逐窗下压。
        /// </remarks>
        public void SetInteractionBlocked(bool isBlocked)
        {
            _interactionBlocked = isBlocked;
        }

        /// <summary>清空可用性缓存，仅供测试隔离使用。</summary>
        public static void ResetForTests()
        {
            // 可用性按实例缓存；此空位为多实例全局缓存留位（当前无全局状态）。
        }

        /// <summary>关停后端并释放宿主资源。</summary>
        public void Shutdown()
        {
        }
    }
}
