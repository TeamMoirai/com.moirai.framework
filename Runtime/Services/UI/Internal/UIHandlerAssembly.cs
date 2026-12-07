using Moirai.Atropos;
using Moirai.Atropos.UI.Core;
using Moirai.Atropos.UI.Runtime;

namespace Moirai.Atropos.UI
{
    /// <summary>
    /// UI 服务装配面：把「复用已登记实例 / 按设置构建」的解析逻辑收在门面之外。
    /// </summary>
    /// <remarks>
    /// 门面 <see cref="UIService"/> 只做转发；登记由生成宿主完成（<c>WarmHandler</c> 绑定即注册），本类不再自行注册。
    /// </remarks>
    internal static class UIHandlerAssembly
    {
        /// <summary>
        /// 解析 UI 服务实例：已登记契约优先，否则按设置构建（注册交由调用方的生成宿主完成）。
        /// </summary>
        /// <returns>可用的 UI 服务实例。</returns>
        internal static IUIService Resolve()
        {
            IUIService registered = GameServices.GetService<IUIService>();
            if (registered != null)
            {
                return registered;
            }

            return new UIServiceBuilder().WithSettings(UISettingsPolicy.Settings).Build();
        }
    }
}
