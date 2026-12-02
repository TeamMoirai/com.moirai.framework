using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 以结构化错误码与描述符/工厂表达后端解析结果；失败时描述符与工厂为空。
    /// </summary>
    public readonly struct UIBackendResolveResult
    {
        /// <summary>获取解析结果错误码。</summary>
        public EUIErrorCode ErrorCode { get; }

        /// <summary>获取解析命中的后端描述符；失败时为 <c>null</c>。</summary>
        public IUIBackendDescriptor Descriptor { get; }

        /// <summary>获取解析命中的后端工厂；失败时为 <c>null</c>。</summary>
        public IUIBackendFactory Factory { get; }

        /// <summary>获取解析是否成功。</summary>
        public bool IsSuccess => ErrorCode == EUIErrorCode.None;

        /// <summary>
        /// 构造后端解析结果。
        /// </summary>
        /// <param name="errorCode">解析结果错误码。</param>
        /// <param name="descriptor">命中的后端描述符；失败时忽略该参数。</param>
        /// <param name="factory">命中的后端工厂；失败时忽略该参数。</param>
        public UIBackendResolveResult(EUIErrorCode errorCode, IUIBackendDescriptor descriptor, IUIBackendFactory factory)
        {
            ErrorCode = errorCode;
            Descriptor = errorCode == EUIErrorCode.None ? descriptor : null;
            Factory = errorCode == EUIErrorCode.None ? factory : null;
        }
    }
}
