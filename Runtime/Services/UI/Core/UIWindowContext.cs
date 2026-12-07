using System.Threading;
using Moirai.Atropos.UI.Binding;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 窗口上下文：Core 在开窗时注入，窗口经其触达 UI 服务、自身句柄、子视图宿主与寿命令牌（§6.3）。
    /// </summary>
    /// <remarks>
    /// 只读不可变。<see cref="LifetimeToken"/> 只在最终销毁时取消，停放与重开不取消； <br />
    /// <see cref="WidgetHost"/> 由目标后端提供，后端未实现子视图能力时为空（创建 Widget 会得到 BackendCapabilityMissing）。
    /// </remarks>
    public sealed class UIWindowContext
    {
        /// <summary>
        /// 构造窗口上下文。
        /// </summary>
        /// <param name="ui">所属 UI 服务。</param>
        /// <param name="handle">窗口句柄。</param>
        /// <param name="widgetHost">后端子视图宿主；未实现时为空。</param>
        /// <param name="lifetimeToken">窗口寿命令牌；最终销毁时取消。</param>
        public UIWindowContext(IUIService ui, UIWindowHandle handle, IUIWidgetHost widgetHost = null,
            CancellationToken lifetimeToken = default)
        {
            UI = ui;
            Handle = handle;
            WidgetHost = widgetHost;
            LifetimeToken = lifetimeToken;
        }

        /// <summary>获取所属 UI 服务。</summary>
        public IUIService UI { get; }

        /// <summary>获取窗口句柄。</summary>
        public UIWindowHandle Handle { get; }

        /// <summary>获取后端子视图宿主；后端未实现子视图能力时为空。</summary>
        public IUIWidgetHost WidgetHost { get; }

        /// <summary>获取窗口寿命令牌：只在最终销毁时取消。</summary>
        public CancellationToken LifetimeToken { get; }
    }
}
