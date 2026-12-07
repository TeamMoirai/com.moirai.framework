using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 后端实例契约：创建宿主、装载视图并负责自身关停。
    /// </summary>
    public interface IUIBackend
    {
        /// <summary>获取后端描述符。</summary>
        IUIBackendDescriptor Descriptor { get; }

        /// <summary>
        /// 初始化后端。
        /// </summary>
        /// <returns>初始化结果错误码。</returns>
        EUIErrorCode Initialize();

        /// <summary>
        /// 创建后端窗口宿主。
        /// </summary>
        /// <returns>新创建的宿主实例。</returns>
        IUIHost CreateHost();

        /// <summary>
        /// 装载一个窗口视图。
        /// </summary>
        /// <param name="request">视图装载请求。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>装载完成的视图。</returns>
        UniTask<IUIView> LoadViewAsync(UIViewLoadRequest request, CancellationToken ct);

        /// <summary>
        /// 设置后端级交互压制：有模态窗在栈内时为真，后端须压制<b>自己所有</b>视图（含后端自建的子根）；
        /// 账本管理的窗口视图已逐窗下压，本调用用于覆盖账本之外的后端自有元素。
        /// </summary>
        /// <param name="isBlocked">是否被模态压制。</param>
        void SetInteractionBlocked(bool isBlocked);

        /// <summary>
        /// 关停后端并释放全部宿主资源。
        /// </summary>
        void Shutdown();
    }
}
