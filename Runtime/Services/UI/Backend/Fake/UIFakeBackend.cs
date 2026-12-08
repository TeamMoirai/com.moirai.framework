using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using Moirai.Atropos.UI.Core;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// 假后端：测试与隔离验证用 IUIBackend，装载即返回假视图或注入的失败码。
    /// </summary>
    public sealed class UIFakeBackend : IUIBackend
    {
        /// <summary>后端描述符。</summary>
        private readonly UIFakeBackendDescriptor _descriptor;

        /// <summary>下一次装载强制失败的错误码；None 表示成功。</summary>
        public EUIErrorCode NextLoadError = EUIErrorCode.None;

        /// <summary>获取后端描述符。</summary>
        public IUIBackendDescriptor Descriptor => _descriptor;

        /// <summary>
        /// 构造假后端。
        /// </summary>
        /// <param name="descriptor">假后端描述符。</param>
        public UIFakeBackend(UIFakeBackendDescriptor descriptor)
        {
            _descriptor = descriptor ?? new UIFakeBackendDescriptor(EUIBackendCapability.Window);
        }

        /// <summary>
        /// 初始化假后端。
        /// </summary>
        /// <returns>恒为 <see cref="EUIErrorCode.None"/>。</returns>
        public EUIErrorCode Initialize()
        {
            return EUIErrorCode.None;
        }

        /// <summary>
        /// 假后端无宿主；恒返回 <c>null</c>。
        /// </summary>
        /// <returns><c>null</c>。</returns>
        public IUIHost CreateHost()
        {
            return null;
        }

        /// <summary>
        /// 装载视图：按注入的失败码返回失败异常或新假视图。
        /// </summary>
        /// <param name="request">视图装载请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>假视图。</returns>
        public UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct)
        {
            if (NextLoadError != EUIErrorCode.None)
            {
                throw new UIException(NextLoadError, $"UIFAKE: 注入装载失败 {NextLoadError}（{request.WindowId}）。");
            }

            return UniTask.FromResult<IUIView>(new UIFakeView());
        }

        /// <summary>后端级交互压制：假后端无渲染落地，记录最近一次值供测试断言。</summary>
        public bool IsInteractionBlocked { get; private set; }

        /// <inheritdoc />
        public void SetInteractionBlocked(bool isBlocked)
        {
            IsInteractionBlocked = isBlocked;
        }

        /// <summary>
        /// 关停假后端。
        /// </summary>
        public void Shutdown()
        {
        }
    }
}
