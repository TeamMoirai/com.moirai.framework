using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 后端工厂契约，公开注册目录按需实例化后端。
    /// </summary>
    public interface IUIBackendFactory
    {
        /// <summary>
        /// 创建后端实例。
        /// </summary>
        /// <returns>新的后端实例。</returns>
        IUIBackend Create();
    }
}
