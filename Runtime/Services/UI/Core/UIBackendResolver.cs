using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 按标识与必需能力解析已登记后端，只返回描述符/工厂或结构化错误，不创建后端实例。
    /// </summary>
    public sealed class UIBackendResolver
    {
        /// <summary>
        /// 解析后端。
        /// </summary>
        /// <param name="backendId">后端标识。</param>
        /// <param name="required">请求必需能力矩阵。</param>
        /// <returns>解析结果；失败时描述符与工厂为空。</returns>
        public UIBackendResolveResult Resolve(string backendId, EUIBackendCapability required)
        {
            if (string.IsNullOrEmpty(backendId))
            {
                return new UIBackendResolveResult(EUIErrorCode.InvalidRequest, null, null);
            }

            if (!UIBackendCatalog.TryGet(backendId, out var descriptor, out var factory))
            {
                return new UIBackendResolveResult(EUIErrorCode.BackendUnavailable, null, null);
            }

            if (!UIBackendCatalog.HasCapabilities(descriptor.Capabilities, required))
            {
                return new UIBackendResolveResult(EUIErrorCode.BackendCapabilityMissing, null, null);
            }

            return new UIBackendResolveResult(EUIErrorCode.None, descriptor, factory);
        }
    }
}
